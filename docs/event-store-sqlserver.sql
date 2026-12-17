-- =====================================================================================
-- 事件库建表脚本（SQL Server 2016+，字段按大华 NET_DEV_EVENT_ACCESS_CTL_INFO）
-- 仅当 Dahua:EventStore:AutoCreate=false 时需要人工执行。
-- 时间列统一存 UTC ticks（BIGINT），读出时由程序按 Dahua:Time:TimeZone 还原偏移。
--
-- 重建（字段已按大华重做，旧表结构不兼容）：
--   DROP TABLE IF EXISTS [AcsEvents];
--   然后执行本脚本（或让 AutoCreate=true 自动建表）
-- =====================================================================================

IF OBJECT_ID(N'[AcsEvents]', N'U') IS NULL
BEGIN
    CREATE TABLE [AcsEvents] (
        [Id]                BIGINT        IDENTITY(1,1) NOT NULL,
        [DedupKey]          NVARCHAR(200) NOT NULL,
        [DedupHash]         NVARCHAR(64)  NOT NULL,
        [DeviceId]          NVARCHAR(128) NOT NULL,
        [Source]            NVARCHAR(32)  NOT NULL,

        -- 大华设备原始字段
        [ChannelId]         INT           NOT NULL,
        [ChannelName]       NVARCHAR(128) NULL,
        [Pts]               FLOAT         NOT NULL,
        [UtcTime]           BIGINT        NULL,
        [RealUtcTime]       BIGINT        NULL,
        [DeviceEventId]     INT           NOT NULL,
        [Direction]         INT           NOT NULL,
        [Status]            BIT           NOT NULL,
        [CardType]          INT           NOT NULL,
        [OpenMethod]        INT           NOT NULL,
        [CardNo]            NVARCHAR(64)  NULL,
        [ReaderId]          NVARCHAR(64)  NULL,
        [UserId]            NVARCHAR(128) NULL,
        [SnapUrl]           NVARCHAR(512) NULL,
        [ErrorCode]         INT           NOT NULL,
        [PunchingRecNo]     INT           NOT NULL,
        [PictureCount]      INT           NOT NULL,
        [ImageIndex]        INT           NOT NULL,
        [SnapFlagMask]      BIGINT        NOT NULL,
        [AttendanceState]   INT           NOT NULL,

        -- 平台运营字段
        [Major]             INT           NOT NULL CONSTRAINT [DF_AcsEvents_Major] DEFAULT 0,  -- 事件主类型（1 报警 / 2 异常 / 3 操作 / 4 事件（报警主机）/ 5 门禁事件）
        [Minor]             INT           NOT NULL CONSTRAINT [DF_AcsEvents_Minor] DEFAULT 0,  -- 事件次类型（含义由 Major 决定）
        [EventSerialNo]     NVARCHAR(128) NULL,
        [EventType]         NVARCHAR(64)  NULL,
        [PayloadFormat]     NVARCHAR(16)  NOT NULL,
        [Payload]           NVARCHAR(MAX) NULL,
        [PayloadBytes]      INT           NOT NULL,
        [PayloadTruncated]  BIT           NOT NULL,
        [PictureFileNames]  NVARCHAR(MAX) NULL,
        [PictureUrl]        NVARCHAR(512) NULL,
        [ForwardPayload]    NVARCHAR(MAX) NULL,
        [QueueProvider]     NVARCHAR(32)  NULL,
        [QueueMessageId]    NVARCHAR(128) NULL,
        [DeliveryAttempts]  INT           NOT NULL,
        [EventTime]         BIGINT        NOT NULL,
        [ReceivedAt]        BIGINT        NOT NULL,
        [EnqueuedAt]        BIGINT        NOT NULL,
        [StoredAt]          BIGINT        NOT NULL,
        CONSTRAINT [PK_AcsEvents] PRIMARY KEY CLUSTERED ([Id] ASC)
    );

    CREATE UNIQUE INDEX [UX_AcsEvents_DedupHash]        ON [AcsEvents] ([DedupHash] ASC);
    CREATE INDEX        [IX_AcsEvents_EventTime]        ON [AcsEvents] ([EventTime] ASC);
    CREATE INDEX        [IX_AcsEvents_ReceivedAt]       ON [AcsEvents] ([ReceivedAt] ASC);
    CREATE INDEX        [IX_AcsEvents_Device_EventTime] ON [AcsEvents] ([DeviceId] ASC, [EventTime] ASC);
    CREATE INDEX        [IX_AcsEvents_ChannelId]        ON [AcsEvents] ([ChannelId] ASC);
    CREATE INDEX        [IX_AcsEvents_OpenMethod]       ON [AcsEvents] ([OpenMethod] ASC);
    CREATE INDEX        [IX_AcsEvents_Status]           ON [AcsEvents] ([Status] ASC);
    CREATE INDEX        [IX_AcsEvents_UserId]           ON [AcsEvents] ([UserId] ASC);
    CREATE INDEX        [IX_AcsEvents_CardNo]           ON [AcsEvents] ([CardNo] ASC);
    CREATE INDEX        [IX_AcsEvents_ErrorCode]        ON [AcsEvents] ([ErrorCode] ASC);
    CREATE INDEX        [IX_AcsEvents_Major_Minor]      ON [AcsEvents] ([Major] ASC, [Minor] ASC);
END;

-- 已有库升级（AutoCreate=false / 旧表）：IF OBJECT_ID 判断不会改老表，需手动补列
IF OBJECT_ID(N'[AcsEvents]', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'[AcsEvents]', N'Major') IS NULL
        ALTER TABLE [AcsEvents] ADD [Major] INT NOT NULL CONSTRAINT [DF_AcsEvents_Major] DEFAULT 0;
    IF COL_LENGTH(N'[AcsEvents]', N'Minor') IS NULL
        ALTER TABLE [AcsEvents] ADD [Minor] INT NOT NULL CONSTRAINT [DF_AcsEvents_Minor] DEFAULT 0;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AcsEvents_Major_Minor' AND object_id = OBJECT_ID(N'[AcsEvents]'))
        CREATE INDEX [IX_AcsEvents_Major_Minor] ON [AcsEvents] ([Major] ASC, [Minor] ASC);
END;
