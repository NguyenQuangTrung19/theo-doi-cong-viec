const path = "/v1/database";
const emptyVersion = '"0"';
const chunkSize = 1_000_000;
const maximumSize = 32 * 1024 * 1024;
const encoder = new TextEncoder();

function response(status, body = null, version) {
  const headers = { "Cache-Control": "no-store, no-transform", "Content-Type": "text/plain; charset=utf-8" };
  if (version) headers.ETag = version;
  return new Response(body, { status, headers });
}

function isAuthorized(request, key) {
  if (typeof key !== "string" || !/^[0-9a-f]{64}$/i.test(key)) return false;
  const supplied = request.headers.get("Authorization");
  const expected = "Bearer " + key;
  return supplied?.length === expected.length &&
    crypto.subtle.timingSafeEqual(encoder.encode(supplied), encoder.encode(expected));
}

async function readDatabase(request, database) {
  const state = database.prepare("SELECT version FROM cloud_state WHERE id = 1");
  const known = request.headers.get("If-None-Match");
  const current = await state.first("version");
  if (known === current) return response(304, null, current);
  if (current === emptyVersion) return response(204, null, current);
  const [metadata, chunks] = await database.batch([
    state,
    database.prepare("SELECT data FROM cloud_chunks ORDER BY position")
  ]);
  return response(200, chunks.results.map(chunk => chunk.data).join(""), metadata.results[0].version);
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
    database.prepare("DELETE FROM cloud_chunks WHERE " + ownsWrite).bind(next)
  ];
  for (let offset = 0; offset < encrypted.length; offset += chunkSize) {
    statements.push(database.prepare("INSERT INTO cloud_chunks (position, data) SELECT ?, ? WHERE " + ownsWrite)
      .bind(offset, encrypted.slice(offset, offset + chunkSize), next));
  }
  const [update] = await database.batch(statements);
  return update.meta.changes === 1 ? response(204, null, next) : response(412);
}

export default {
  async fetch(request, environment) {
    if (new URL(request.url).pathname !== path) return response(404);
    if (!isAuthorized(request, environment.DANGUY_ACCESS_KEY)) return response(401);
    if (request.method === "GET") return readDatabase(request, environment.DB);
    if (request.method === "PUT") return writeDatabase(request, environment.DB);
    return response(405);
  }
};
