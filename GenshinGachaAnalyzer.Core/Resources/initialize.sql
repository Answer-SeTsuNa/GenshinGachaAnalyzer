PRAGMA foreign_keys = ON;
PRAGMA journal_mode = WAL;
PRAGMA synchronous = FULL;
BEGIN IMMEDIATE;
CREATE TABLE IF NOT EXISTS accounts (
    uid TEXT PRIMARY KEY NOT NULL,
    nickname TEXT,
    lang TEXT,
    last_updated TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS records (
    id TEXT PRIMARY KEY NOT NULL,
    uid TEXT NOT NULL REFERENCES accounts(uid),
    gacha_type TEXT NOT NULL CHECK(gacha_type IN ('100','200','301','302','400','500')),
    item_id TEXT NOT NULL,
    name TEXT,
    item_type TEXT,
    rank_type TEXT,
    count TEXT,
    time TEXT NOT NULL,
    source TEXT NOT NULL CHECK(source IN ('游戏获取','UIGF导入'))
);
CREATE INDEX IF NOT EXISTS ix_records_uid_pool_time ON records(uid, gacha_type, time, id);
-- 仅记录已完成同步的边界。NULL 表示第一次向前补齐尚未完成。
CREATE TABLE IF NOT EXISTS fetch_checkpoints (
    uid TEXT NOT NULL REFERENCES accounts(uid) ON DELETE CASCADE,
    pool TEXT NOT NULL,
    record_id TEXT,
    PRIMARY KEY(uid, pool)
);
CREATE TABLE IF NOT EXISTS account_sync (
    uid TEXT PRIMARY KEY REFERENCES accounts(uid) ON DELETE CASCADE,
    official_name TEXT, server TEXT, source TEXT, synced_at TEXT, sync_source TEXT, outcome TEXT
);
CREATE TABLE IF NOT EXISTS pool_checks (
    uid TEXT NOT NULL REFERENCES accounts(uid) ON DELETE CASCADE,
    pool TEXT NOT NULL, pending INTEGER NOT NULL, conflicts INTEGER NOT NULL DEFAULT 0,
    checked_at TEXT, PRIMARY KEY(uid,pool)
);
-- 玩家对动画的回忆独立于不可变的祈愿记录，不导出至 UIGF。
CREATE TABLE IF NOT EXISTS radiance_notes (
    uid TEXT NOT NULL REFERENCES accounts(uid) ON DELETE CASCADE,
    record_id TEXT NOT NULL,
    observed INTEGER NOT NULL CHECK(observed IN (0,1)),
    PRIMARY KEY(uid,record_id)
);
CREATE TABLE IF NOT EXISTS wish_plans (
    uid TEXT PRIMARY KEY REFERENCES accounts(uid) ON DELETE CASCADE,
    item_id TEXT NOT NULL, goal INTEGER NOT NULL, budget INTEGER NOT NULL, last_record TEXT NOT NULL
);
-- 数据原则在数据库层同样生效：禁止逐条修改、删除；明确确认后的整账号清空由专用维护事务执行。
CREATE TRIGGER IF NOT EXISTS immutable_records_update BEFORE UPDATE ON records
BEGIN SELECT RAISE(ABORT, '抽卡记录不可修改'); END;
CREATE TRIGGER IF NOT EXISTS immutable_records_delete BEFORE DELETE ON records
BEGIN SELECT RAISE(ABORT, '抽卡记录不可删除'); END;
PRAGMA user_version = 1;
COMMIT;

