-- The relay's tables, for reading. worker.js makes them itself; a test keeps the two the same.
CREATE TABLE IF NOT EXISTS feeds (
  id      TEXT PRIMARY KEY,             -- 32 hex digits
  token   TEXT NOT NULL,                -- hex SHA-256 of the bearer token as sent
  made    INTEGER NOT NULL,             -- Unix seconds
  written INTEGER NOT NULL,             -- the last accepted write: the 90 days count from here
  dead    INTEGER NOT NULL DEFAULT 0,   -- 0 = live; else the Unix seconds since which it is a tombstone
  blobs   INTEGER NOT NULL DEFAULT 0,
  bytes   INTEGER NOT NULL DEFAULT 0,   -- of its blobs' bodies
  day     TEXT NOT NULL DEFAULT '',     -- the UTC day that writes counts
  writes  INTEGER NOT NULL DEFAULT 0    -- never 0 once the batch that made the feed is through
) WITHOUT ROWID;
CREATE INDEX IF NOT EXISTS feeds_dead ON feeds (dead);
CREATE TABLE IF NOT EXISTS blobs (
  feed   TEXT NOT NULL,
  name   TEXT NOT NULL,
  size   INTEGER NOT NULL,
  hash   TEXT NOT NULL,                 -- X-Hash: the first 16 hex digits of SHA-256 over body
  stored INTEGER NOT NULL,              -- X-Stored
  body   BLOB NOT NULL,                 -- last, so that the columns before it are read without it
  PRIMARY KEY (feed, name)
) WITHOUT ROWID;
CREATE TABLE IF NOT EXISTS codes (     -- pairing codes; a used one keeps its row, body emptied, until the cron
  id   TEXT PRIMARY KEY,
  made INTEGER NOT NULL,
  used INTEGER NOT NULL DEFAULT 0,
  body BLOB NOT NULL
) WITHOUT ROWID;
CREATE TABLE IF NOT EXISTS counts (    -- the day's counters, and the day's salt
  day  TEXT NOT NULL,
  what TEXT NOT NULL,                   -- writes, feeds, codes, feeds:<address>, codes:<address>, salt
  n    INTEGER NOT NULL DEFAULT 0,
  salt TEXT,
  PRIMARY KEY (day, what)
) WITHOUT ROWID;
