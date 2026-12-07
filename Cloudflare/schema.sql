CREATE TABLE IF NOT EXISTS cloud_state (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    version TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS cloud_chunks (
    position INTEGER PRIMARY KEY,
    data TEXT NOT NULL
);

INSERT OR IGNORE INTO cloud_state (id, version) VALUES (1, '"0"');
