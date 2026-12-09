const path = "/v1/database";
const emptyVersion = '"0"';
const chunkSize = 1_000_000;
const maximumSize = 32 * 1024 * 1024;
const maximumUpdateSize = 256 * 1024;
const pageSize = 32;
const encoder = new TextEncoder();
const protocolHeader = "X-DangUy-Roles";
const baseHeader = "X-DangUy-Base";
const updatesHeader = "X-DangUy-Updates";

function response(status, body = null, version) {
  const headers = { "Cache-Control": "no-store, no-transform", "Content-Type": "text/plain; charset=utf-8" };
  if (version) headers.ETag = version;
  return new Response(body, { status, headers });
}

async function authenticate(request, environment) {
  const supplied = /^Bearer ([0-9a-f]{64})$/i.exec(request.headers.get("Authorization") ?? "");
  if (!supplied) return null;
  const key = supplied[1].toUpperCase();
  const root = environment.DANGUY_ACCESS_KEY;
  if (typeof root === "string" && /^[0-9a-f]{64}$/i.test(root) &&
      crypto.subtle.timingSafeEqual(encoder.encode(key), encoder.encode(root.toUpperCase()))) return { role: 1 };
  const digest = await crypto.subtle.digest("SHA-256", encoder.encode(key));
  const hash = Array.from(new Uint8Array(digest), value => value.toString(16).padStart(2, "0")).join("").toUpperCase();
  return environment.DB.prepare(`SELECT role, encrypted_data_key FROM cloud_members
    JOIN cloud_accounts ON member_id = id WHERE key_hash = ?`).bind(hash).first();
}

function databaseResponse(status, body, state) {
  const result = response(status, body, state.version);
  result.headers.set(baseHeader, state.base);
  result.headers.set(updatesHeader, String(state.lastUpdate));
  return result;
}

async function readDatabase(request, database) {
  const metadata = database.prepare(`SELECT version,
    COALESCE((SELECT base_version FROM cloud_work_updates ORDER BY sequence DESC LIMIT 1), version) AS base,
    COALESCE((SELECT MAX(sequence) FROM cloud_work_updates), 0) AS lastUpdate FROM cloud_state WHERE id = 1`);
  const state = await metadata.first();
  const managed = request.headers.get(protocolHeader) === "1";
  if (state.lastUpdate && !managed) return response(426);
  const known = request.headers.get("If-None-Match");
  if (known === state.version) return databaseResponse(304, null, state);
  if (state.version === emptyVersion || managed && request.headers.get(baseHeader) === state.base)
    return databaseResponse(204, null, state);
  const [latest, chunks] = await database.batch([
    metadata,
    database.prepare("SELECT data FROM cloud_chunks ORDER BY position")
  ]);
  const current = latest.results[0];
  if (current.lastUpdate && !managed) return response(426);
  return databaseResponse(200, chunks.results.map(chunk => chunk.data).join(""), current);
}

async function writeDatabase(request, database) {
  const previous = request.headers.get("If-Match");
  if (!previous || !/^"(0|[0-9a-f-]{36})"$/.test(previous)) return response(428);
  const size = Number(request.headers.get("Content-Length"));
  if (!Number.isSafeInteger(size) || size < 40 || size > maximumSize) return response(413);
  const encrypted = await request.text();
  if (encrypted.length !== size || encrypted.length % 4 !== 0) return response(400);

  const next = '"' + crypto.randomUUID() + '"';
  const ownsWrite = "(SELECT version FROM cloud_state WHERE id = 1) = ?";
  const statements = [
    database.prepare("UPDATE cloud_state SET version = ? WHERE id = 1 AND version = ?").bind(next, previous),
    database.prepare("DELETE FROM cloud_chunks WHERE " + ownsWrite).bind(next),
    database.prepare("DELETE FROM cloud_work_updates WHERE " + ownsWrite).bind(next)
  ];
  for (let offset = 0; offset < encrypted.length; offset += chunkSize) {
    statements.push(database.prepare("INSERT INTO cloud_chunks (position, data) SELECT ?, ? WHERE " + ownsWrite)
      .bind(offset, encrypted.slice(offset, offset + chunkSize), next));
  }
  const [update] = await database.batch(statements);
  return update.meta.changes === 1 ? response(204, null, next) : response(412);
}

async function writeProgress(request, database) {
  const previous = request.headers.get("If-Match");
  if (!previous || !/^"[0-9a-f-]{36}"$/.test(previous)) return response(428);
  const size = Number(request.headers.get("Content-Length"));
  if (!Number.isSafeInteger(size) || size < 40 || size > maximumUpdateSize) return response(413);
  const payload = await request.text();
  if (payload.length !== size || size % 4 || !/^[A-Za-z0-9+/]+={0,2}$/.test(payload)) return response(400);

  const next = '"' + crypto.randomUUID() + '"';
  const [update] = await database.batch([
    database.prepare("UPDATE cloud_state SET version = ? WHERE id = 1 AND version = ?").bind(next, previous),
    database.prepare(`INSERT INTO cloud_work_updates (version, base_version, moment, payload)
      SELECT ?, COALESCE((SELECT base_version FROM cloud_work_updates ORDER BY sequence DESC LIMIT 1), ?), ?, ?
      WHERE (SELECT version FROM cloud_state WHERE id = 1) = ?`).bind(next, previous, new Date().toISOString(), payload, next)
  ]);
  return update.meta.changes === 1 ? response(204, null, next) : response(412);
}

async function readProgress(request, database, url) {
  const after = Number(url.searchParams.get("after"));
  if (!Number.isSafeInteger(after) || after < 0) return response(400);
  const [state, updates] = await database.batch([
    database.prepare("SELECT version FROM cloud_state WHERE id = 1"),
    database.prepare(`SELECT sequence AS Sequence, moment AS Moment, payload AS Payload
      FROM cloud_work_updates WHERE sequence > ? ORDER BY sequence LIMIT ?`).bind(after, pageSize)
  ]);
  if (request.headers.get("If-Match") !== state.results[0].version) return response(412);
  return Response.json(updates.results, { headers: { "Cache-Control": "no-store" } });
}

async function manageMembers(request, database, memberId) {
  if (request.method === "GET" && !memberId) {
    const { results } = await database.prepare(`SELECT id AS Id, name AS Name, role AS Role, username AS Username
      FROM cloud_members JOIN cloud_accounts ON member_id = id ORDER BY name COLLATE NOCASE, id`).all();
    return Response.json(results, { headers: { "Cache-Control": "no-store" } });
  }
  if (request.method === "POST" && !memberId) {
    const size = Number(request.headers.get("Content-Length"));
    if (size < 1 || size > 4096) return response(413);
    const member = await request.json().catch(() => null);
    if (typeof member?.Id !== "string" || !isMemberId(member.Id) || typeof member.Name !== "string" ||
        !member.Name.trim() || member.Name.trim().length > 100 || typeof member.KeyHash !== "string" || !/^[A-F0-9]{64}$/.test(member.KeyHash) ||
        typeof member.Username !== "string" || !/^[a-z0-9._-]{3,48}$/.test(member.Username) ||
        typeof member.EncryptedDataKey !== "string" || !/^[A-Za-z0-9+/]{80}$/.test(member.EncryptedDataKey)) return response(400);
    const id = member.Id.toLowerCase();
    try {
      await database.batch([
        database.prepare("INSERT INTO cloud_members (id, name, key_hash, role) VALUES (?, ?, ?, 0)").bind(id, member.Name.trim(), member.KeyHash),
        database.prepare("INSERT INTO cloud_accounts (member_id, username, encrypted_data_key) VALUES (?, ?, ?)")
          .bind(id, member.Username, member.EncryptedDataKey)
      ]);
    } catch (error) {
      if (!String(error).includes("UNIQUE constraint failed")) throw error;
      return response(409);
    }
    return response(204);
  }
  if (request.method === "PUT" && isMemberId(memberId)) {
    const result = await database.prepare("UPDATE cloud_members SET role = 1 WHERE id = ? AND id IN (SELECT member_id FROM cloud_accounts)")
      .bind(memberId.toLowerCase()).run();
    return response(result.meta.changes ? 204 : 404);
  }
  return response(405);
}

function isMemberId(value) {
  return /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(value) && value !== "00000000-0000-0000-0000-000000000000";
}

export default {
  async fetch(request, environment) {
    const url = new URL(request.url);
    const pathname = url.pathname;
    const memberRoute = pathname === "/v1/members" || pathname.startsWith("/v1/members/");
    if (pathname !== path && pathname !== "/v1/work-updates" && pathname !== "/v1/session" && !memberRoute) return response(404);
    const account = await authenticate(request, environment);
    if (account === null) return response(401);
    const { role, encrypted_data_key } = account;
    if (pathname === "/v1/session") {
      if (request.method !== "GET") return response(405);
      if (!encrypted_data_key) return response(401);
      return Response.json({ EncryptedDataKey: encrypted_data_key }, { headers: { "Cache-Control": "no-store" } });
    }
    const database = environment.DB;
    const managed = request.headers.get(protocolHeader) === "1";
    let result;
    if (memberRoute) {
      result = role === 1 ? await manageMembers(request, database, pathname.slice("/v1/members/".length)) : response(403);
    } else if (pathname === "/v1/work-updates") {
      if (request.method === "GET") result = await readProgress(request, database, url);
      else if (request.method === "POST") result = await writeProgress(request, database);
    } else if (request.method === "GET") {
      result = !managed && role === 0 ? response(426) : await readDatabase(request, database);
    } else if (request.method === "PUT") {
      result = role !== 1 ? response(403) : !managed ? response(426) : await writeDatabase(request, database);
    }
    result ??= response(405);
    result.headers.set("X-DangUy-Role", role === 1 ? "Admin" : "Specialist");
    result.headers.set("X-DangUy-Accounts", "1");
    return result;
  }
};
