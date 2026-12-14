-- =====================================================================================
-- 事件库建表脚本（MySQL 5.7+ / 8.x，utf8mb4，字段按大华 NET_DEV_EVENT_ACCESS_CTL_INFO）
-- 仅当 Dahua:EventStore:AutoCreate=false 时需要人工执行。
-- 时间列统一存 UTC ticks（BIGINT），读出时由程序按 Dahua:Time:TimeZone 还原偏移。
--
-- 重建（字段已按大华重做，旧表结构不兼容）：
--   DROP TABLE IF EXISTS `AcsEvents`;
--   然后执行本脚本（或让 AutoCreate=true 自动建表）
-- =====================================================================================

CREATE TABLE IF NOT EXISTS `AcsEvents` (
    `Id`                BIGINT       NOT NULL AUTO_INCREMENT,
    `DedupKey`          VARCHAR(200) NOT NULL,
    `DedupHash`         VARCHAR(64)  NOT NULL,
    `DeviceId`          VARCHAR(128) NOT NULL,
    `Source`            VARCHAR(32)  NOT NULL,

    -- 大华设备原始字段
    `ChannelId`         INT          NOT NULL,
    `ChannelName`       VARCHAR(128) NULL,
    `Pts`               DOUBLE       NOT NULL,
    `UtcTime`           BIGINT       NULL,
    `RealUtcTime`       BIGINT       NULL,
    `DeviceEventId`     INT          NOT NULL,
    `Direction`         INT          NOT NULL,
    `Status`            TINYINT(1)   NOT NULL,
    `CardType`          INT          NOT NULL,
    `OpenMethod`        INT          NOT NULL,
    `CardNo`            VARCHAR(64)  NULL,
    `ReaderId`          VARCHAR(64)  NULL,
    `UserId`            VARCHAR(128) NULL,
    `SnapUrl`           VARCHAR(512) NULL,
    `ErrorCode`         INT          NOT NULL,
    `PunchingRecNo`     INT          NOT NULL,
    `PictureCount`      INT          NOT NULL,
    `ImageIndex`        INT          NOT NULL,
    `SnapFlagMask`      BIGINT       NOT NULL,
    `AttendanceState`   INT          NOT NULL,

    -- 平台运营字段
    `EventSerialNo`     VARCHAR(128) NULL,
    `EventType`         VARCHAR(64)  NULL,
    `PayloadFormat`     VARCHAR(16)  NOT NULL,
    `Payload`           LONGTEXT     NULL,
    `PayloadBytes`      INT          NOT NULL,
    `PayloadTruncated`  TINYINT(1)   NOT NULL,
    `PictureFileNames`  LONGTEXT     NULL,
    `PictureUrl`        VARCHAR(512) NULL,
    `ForwardPayload`    LONGTEXT     NULL,
    `QueueProvider`     VARCHAR(32)  NULL,
    `QueueMessageId`    VARCHAR(128) NULL,
    `DeliveryAttempts`  INT          NOT NULL,
    `EventTime`         BIGINT       NOT NULL,
    `ReceivedAt`        BIGINT       NOT NULL,
    `EnqueuedAt`        BIGINT       NOT NULL,
    `StoredAt`          BIGINT       NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_AcsEvents_DedupHash`        (`DedupHash`),
    KEY        `IX_AcsEvents_EventTime`        (`EventTime`),
    KEY        `IX_AcsEvents_ReceivedAt`       (`ReceivedAt`),
    KEY        `IX_AcsEvents_Device_EventTime` (`DeviceId`, `EventTime`),
    KEY        `IX_AcsEvents_ChannelId`        (`ChannelId`),
    KEY        `IX_AcsEvents_OpenMethod`       (`OpenMethod`),
    KEY        `IX_AcsEvents_Status`           (`Status`),
    KEY        `IX_AcsEvents_UserId`           (`UserId`),
    KEY        `IX_AcsEvents_CardNo`           (`CardNo`),
    KEY        `IX_AcsEvents_ErrorCode`        (`ErrorCode`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;
