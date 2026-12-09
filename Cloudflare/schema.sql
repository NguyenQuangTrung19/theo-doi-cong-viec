CREATE TABLE IF NOT EXISTS cloud_state (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    version TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS cloud_chunks (
    position INTEGER PRIMARY KEY,
    data TEXT NOT NULL
);

INSERT OR IGNORE INTO cloud_state (id, version) VALUES (1, '"0"');

CREATE TABLE IF NOT EXISTS cloud_work_updates (
    sequence INTEGER PRIMARY KEY AUTOINCREMENT,
    version TEXT NOT NULL UNIQUE,
    base_version TEXT NOT NULL,
    moment TEXT NOT NULL,
    payload TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS cloud_members (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    key_hash TEXT NOT NULL UNIQUE,
    role INTEGER NOT NULL CHECK (role IN (0, 1))
);

CREATE TABLE IF NOT EXISTS cloud_accounts (
    member_id TEXT PRIMARY KEY REFERENCES cloud_members(id),
    username TEXT NOT NULL UNIQUE,
    encrypted_data_key TEXT NOT NULL
);
