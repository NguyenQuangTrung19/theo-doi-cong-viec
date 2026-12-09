import { spawnSync } from "node:child_process";
import { randomBytes } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

const directory = fileURLToPath(new URL(".", import.meta.url));
const destination = join(directory, "deployment");
const wrangler = join(directory, "node_modules", "wrangler", "bin", "wrangler.js");
const profileFile = join(destination, "profile.json");
const configuration = join(destination, "wrangler.json");
const keyName = "DANGUY_ACCESS_KEY";

function run(command, { input, quiet = false } = {}) {
  const result = spawnSync(process.execPath, [wrangler, ...command], {
    cwd: directory, encoding: "utf8", input, windowsHide: true, maxBuffer: 8 * 1024 * 1024
  });
  if (!quiet || result.status !== 0) {
    process.stdout.write(result.stdout ?? "");
    process.stderr.write(result.stderr ?? "");
  }
  if (result.error) throw result.error;
  if (result.status !== 0) throw new Error("Wrangler chưa hoàn tất bước «" + command.slice(0, 2).join(" ") + "».");
  return result.stdout;
}

function saveProfile(profile) {
  const temporary = profileFile + ".tmp";
  writeFileSync(temporary, JSON.stringify(profile, null, 2) + "\n", { mode: 0o600 });
  renameSync(temporary, profileFile);
}

async function deploy() {
  if (!existsSync(wrangler)) throw new Error("Hãy chạy npm ci trong thư mục Cloudflare trước.");
  run(["whoami", "--json"], { quiet: true });
  mkdirSync(destination, { recursive: true, mode: 0o700 });
  if (!existsSync(profileFile)) {
    const profile = {
      name: "danguy-data-" + randomBytes(5).toString("hex"),
      accessKey: randomBytes(32).toString("hex"),
      dataKey: randomBytes(32).toString("hex"),
      rolesEnabled: true
    };
    writeFileSync(profileFile, JSON.stringify(profile, null, 2) + "\n", { flag: "wx", mode: 0o600 });
  }
  const profile = JSON.parse(readFileSync(profileFile, "utf8"));
  if (!profile.rolesEnabled && !profile.pendingAccessKey) {
    profile.pendingAccessKey = randomBytes(32).toString("hex");
    saveProfile(profile);
  }
  const accessKey = profile.pendingAccessKey ?? profile.accessKey;
  let database = JSON.parse(run(["d1", "list", "--json"], { quiet: true }))
    .find(item => item.name === profile.name);
  if (!database) {
    run(["d1", "create", profile.name, "--location", "apac"]);
    database = JSON.parse(run(["d1", "list", "--json"], { quiet: true })).find(item => item.name === profile.name);
  }
  if (!database?.uuid) throw new Error("Chưa tìm thấy cơ sở dữ liệu D1 vừa tạo.");

  const template = JSON.parse(readFileSync(join(directory, "wrangler.jsonc"), "utf8"));
  const config = {
    ...template,
    name: profile.name,
    main: "../worker.mjs",
    d1_databases: [{ binding: "DB", database_name: profile.name, database_id: database.uuid }]
  };
  writeFileSync(configuration, JSON.stringify(config, null, 2) + "\n");
  run(["d1", "execute", "DB", "--remote", "--file", join(directory, "schema.sql"), "--config", configuration, "--yes"]);
  const output = run(["deploy", "--config", configuration]);
  const host = output.match(/https:\/\/([a-z0-9-]+\.[a-z0-9-]+\.workers\.dev)\b/i)?.[1];
  if (!host) throw new Error("Chưa lấy được địa chỉ workers.dev. Kiểm tra subdomain Workers của tài khoản.");
  run(["secret", "put", keyName, "--config", configuration], { input: accessKey + "\n" });

  const endpoint = "https://" + host + "/v1/database";
  const response = await fetch(endpoint, {
    headers: { Authorization: "Bearer " + accessKey, "If-None-Match": '"0"', "X-DangUy-Roles": "1" },
    signal: AbortSignal.timeout(30_000)
  });
  await response.body?.cancel();
  if (![200, 204, 304].includes(response.status) || !response.headers.get("ETag") ||
      response.headers.get("X-DangUy-Role") !== "Admin" || response.headers.get("X-DangUy-Accounts") !== "1")
    throw new Error("Worker chưa xác nhận được kết nối dữ liệu. HTTP " + response.status);

  const invite = "DANGUY-CLOUD1-" + Buffer.from(JSON.stringify({
    Address: host, Port: 443, Fingerprint: "", Key: accessKey, DataKey: profile.dataKey
  })).toString("base64");
  const inviteFile = join(destination, "ma-ket-noi.txt");
  writeFileSync(inviteFile, invite + "\n", { mode: 0o600 });
  if (profile.pendingAccessKey) {
    profile.accessKey = accessKey;
    profile.rolesEnabled = true;
    delete profile.pendingAccessKey;
    saveProfile(profile);
    console.log("Đã thay mã kết nối Cloudflare dùng chung cũ bằng mã Admin.");
  }
  console.log("Đã kiểm tra kết nối tại " + host);
  console.log("Mã kết nối đã được lưu tại " + inviteFile);
}

deploy().catch(error => {
  console.error(error.message);
  process.exitCode = 1;
});
