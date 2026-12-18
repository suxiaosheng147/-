-- =====================================================================================
-- 事件库建表脚本（SQLite，字段按大华 NET_DEV_EVENT_ACCESS_CTL_INFO）
-- 仅当 Dahua:EventStore:AutoCreate=false 时需要人工执行。
-- 时间列统一存 UTC ticks（INTEGER），读出时由程序按 Dahua:Time:TimeZone 还原偏移。
--
-- 重建（字段已按大华重做，旧表结构不兼容）：
--   DROP TABLE IF EXISTS "AcsEvents";
--   然后执行本脚本（或让 AutoCreate=true 自动建表）
-- =====================================================================================

CREATE TABLE IF NOT EXISTS "AcsEvents" (
    "Id"                INTEGER NOT NULL CONSTRAINT "PK_AcsEvents" PRIMARY KEY AUTOINCREMENT,
    "DedupKey"          TEXT    NOT NULL,
    "DedupHash"         TEXT    NOT NULL,
    "DeviceId"          TEXT    NOT NULL,
    "Source"            TEXT    NOT NULL,

    -- 大华设备原始字段（NET_DEV_EVENT_ACCESS_CTL_INFO）
    "ChannelId"         INTEGER NOT NULL,
    "ChannelName"       TEXT    NULL,
    "Pts"               REAL    NOT NULL,
    "UtcTime"           INTEGER NULL,
    "RealUtcTime"       INTEGER NULL,
    "DeviceEventId"     INTEGER NOT NULL,
    "Direction"         INTEGER NOT NULL,
    "Status"            INTEGER NOT NULL,
    "CardType"          INTEGER NOT NULL,
    "OpenMethod"        INTEGER NOT NULL,
    "CardNo"            TEXT    NULL,
    "ReaderId"          TEXT    NULL,
    "UserId"            TEXT    NULL,
    "SnapUrl"           TEXT    NULL,
    "ErrorCode"         INTEGER NOT NULL,
    "PunchingRecNo"     INTEGER NOT NULL,
    "PictureCount"      INTEGER NOT NULL,
    "ImageIndex"        INTEGER NOT NULL,
    "SnapFlagMask"      INTEGER NOT NULL,
    "AttendanceState"   INTEGER NOT NULL,

    -- 平台运营字段
    "Major"             INTEGER NOT NULL DEFAULT 0,  -- 事件主类型（1 报警 / 2 异常 / 3 操作 / 4 事件（报警主机）/ 5 门禁事件）
    "Minor"             INTEGER NOT NULL DEFAULT 0,  -- 事件次类型（含义由 Major 决定）
    "EventSerialNo"     TEXT    NULL,
    "EventType"         TEXT    NULL,
    "PayloadFormat"     TEXT    NOT NULL,
    "Payload"           TEXT    NULL,
    "PayloadBytes"      INTEGER NOT NULL,
    "PayloadTruncated"  INTEGER NOT NULL,
    "PictureFileNames"  TEXT    NULL,
    "PictureUrl"        TEXT    NULL,
    "ForwardPayload"    TEXT    NULL,
    "QueueProvider"     TEXT    NULL,
    "QueueMessageId"    TEXT    NULL,
    "DeliveryAttempts"  INTEGER NOT NULL,
    "EventTime"         INTEGER NOT NULL,
    "ReceivedAt"        INTEGER NOT NULL,
    "EnqueuedAt"        INTEGER NOT NULL,
    "StoredAt"          INTEGER NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "UX_AcsEvents_DedupHash"        ON "AcsEvents" ("DedupHash");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_EventTime"        ON "AcsEvents" ("EventTime");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_ReceivedAt"       ON "AcsEvents" ("ReceivedAt");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_Device_EventTime" ON "AcsEvents" ("DeviceId", "EventTime");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_ChannelId"        ON "AcsEvents" ("ChannelId");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_OpenMethod"       ON "AcsEvents" ("OpenMethod");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_Status"           ON "AcsEvents" ("Status");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_UserId"           ON "AcsEvents" ("UserId");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_CardNo"           ON "AcsEvents" ("CardNo");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_ErrorCode"        ON "AcsEvents" ("ErrorCode");
CREATE INDEX        IF NOT EXISTS "IX_AcsEvents_Major_Minor"      ON "AcsEvents" ("Major", "Minor");

-- =====================================================================================
-- 旧库升级（仅当表已存在、且缺少 Major/Minor 两列时执行；新库/已重建的表请跳过本节）：
--   ALTER TABLE "AcsEvents" ADD COLUMN "Major" INTEGER NOT NULL DEFAULT 0;
--   ALTER TABLE "AcsEvents" ADD COLUMN "Minor" INTEGER NOT NULL DEFAULT 0;
--   CREATE INDEX IF NOT EXISTS "IX_AcsEvents_Major_Minor" ON "AcsEvents" ("Major", "Minor");
-- =====================================================================================
