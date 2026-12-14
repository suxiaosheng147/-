namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>事件队列后端。</summary>
    public enum AcsEventQueueProvider
    {
        /// <summary>进程内队列（单机默认）。</summary>
        None,

        /// <summary>Windows 消息队列（mqrt.dll）。</summary>
        Msmq,

        /// <summary>RabbitMQ（AMQP 0-9-1）。</summary>
        RabbitMq,
    }

    /// <summary>
    /// 门禁事件队列配置（配置节 <c>Dahua:EventQueue</c>）。
    ///
    /// 生产端（SDK 回调 / 对账 / 手工补录）只把事件信封投进队列，
    /// 判定与落库在消费端做；队列不可用时事件先落 Spool 文件，恢复后可重放。
    /// </summary>
    public sealed class AcsEventQueueOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:EventQueue";

        /// <summary>是否启用队列（关闭时事件走进程内直通）。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>队列后端：None / Msmq / RabbitMq。</summary>
        public string Provider { get; set; } = nameof(AcsEventQueueProvider.None);

        /// <summary>队列名（MSMQ 为私有队列路径末段，RabbitMQ 为 queue 名）。</summary>
        public string QueueName { get; set; } = "dahua-events";

        /// <summary>生产端待发送缓冲上限（超过后落 Spool 文件）。</summary>
        public int PendingBufferSize { get; set; } = 50000;

        /// <summary>投递失败重试次数。</summary>
        public int PublishMaxAttempts { get; set; } = 5;

        /// <summary>投递失败重试间隔（秒）。</summary>
        public int PublishRetryDelaySeconds { get; set; } = 3;

        /// <summary>死信文件（超过消费重试上限的消息落这里，jsonl）。</summary>
        public string DeadLetterFile { get; set; } = "./logs/dahua-queue/deadletter.jsonl";

        /// <summary>Spool 落盘目录（队列不可用或回调线程来不及时写这里）。</summary>
        public string SpoolDirectory { get; set; } = "./logs/dahua-queue/spool/";

        /// <summary>启动时是否重放 Spool 目录里未处理的事件。</summary>
        public bool ReplaySpoolOnStartup { get; set; } = true;

        /// <summary>重放 Spool 时向前回看的天数。</summary>
        public int ReplaySpoolDays { get; set; } = 2;

        /// <summary>Spool 文件保留天数（超期清理；<c>&lt;=0</c> 不清理）。</summary>
        public int SpoolRetentionDays { get; set; } = 7;

        /// <summary>消费者配置。</summary>
        public ConsumerOptions Consumer { get; set; } = new();

        /// <summary>MSMQ 配置。</summary>
        public MsmqOptions Msmq { get; set; } = new();

        /// <summary>RabbitMQ 配置。</summary>
        public RabbitMqOptions RabbitMq { get; set; } = new();

        /// <summary>把配置里的 Provider 文本解析为枚举（无法识别时回退 None）。</summary>
        public AcsEventQueueProvider ResolveProvider()
        {
            if (Enum.TryParse<AcsEventQueueProvider>(Provider?.Trim(), ignoreCase: true, out var parsed))
            {
                return parsed;
            }

            return AcsEventQueueProvider.None;
        }

        /// <summary>消费者配置。</summary>
        public sealed class ConsumerOptions
        {
            /// <summary>是否启用消费者（关闭时只投递不落库，仅排障用）。</summary>
            public bool Enabled { get; set; } = true;

            /// <summary>单批最大条数。</summary>
            public int BatchSize { get; set; } = 100;

            /// <summary>取不到消息时的等待间隔（毫秒）。</summary>
            public int FlushIntervalMs { get; set; } = 1000;

            /// <summary>消费失败的最大重试次数，超过后进死信。</summary>
            public int MaxAttempts { get; set; } = 5;

            /// <summary>重投前的等待（秒）。</summary>
            public int RetryDelaySeconds { get; set; } = 5;

            /// <summary>是否下载/落盘抓拍图（大华回调已带图，主要影响对账补漏）。</summary>
            public bool DownloadPictures { get; set; } = true;

            /// <summary>单批最多下载多少张图（限流）。</summary>
            public int MaxPictureDownloadsPerBatch { get; set; } = 50;
        }

        /// <summary>MSMQ 配置。</summary>
        public sealed class MsmqOptions
        {
            /// <summary>私有队列路径；留空时用 <c>.\Private$\{QueueName}</c>。</summary>
            public string QueuePath { get; set; } = string.Empty;

            /// <summary>队列不存在时自动创建。</summary>
            public bool CreateIfMissing { get; set; } = true;

            /// <summary>是否使用事务性队列。</summary>
            public bool Transactional { get; set; }

            /// <summary>接收超时（毫秒）。</summary>
            public int ReceiveTimeoutMs { get; set; } = 2000;

            /// <summary>单条消息最大字节数。</summary>
            public int MaxMessageBytes { get; set; } = 4 * 1024 * 1024;

            /// <summary>消息标签前缀（便于在队列里辨认）。</summary>
            public string LabelPrefix { get; set; } = "dahua-event:";

            /// <summary>重连间隔（秒）。</summary>
            public int ReconnectDelaySeconds { get; set; } = 5;

            /// <summary>队列可用性检查间隔（秒）。</summary>
            public int QueueCheckSeconds { get; set; } = 30;
        }

        /// <summary>RabbitMQ 配置。</summary>
        public sealed class RabbitMqOptions
        {
            /// <summary>Broker 地址。</summary>
            public string HostName { get; set; } = "127.0.0.1";

            /// <summary>Broker 端口。</summary>
            public int Port { get; set; } = 5672;

            /// <summary>虚拟主机。</summary>
            public string VirtualHost { get; set; } = "/";

            /// <summary>用户名。</summary>
            public string UserName { get; set; } = "guest";

            /// <summary>密码。</summary>
            public string Password { get; set; } = "guest";

            /// <summary>是否使用 TLS。</summary>
            public bool UseTls { get; set; }

            /// <summary>队列是否持久化。</summary>
            public bool Durable { get; set; } = true;

            /// <summary>单次预取条数。</summary>
            public ushort PrefetchCount { get; set; } = 50;

            /// <summary>单条消息最大字节数。</summary>
            public int MaxMessageBytes { get; set; } = 4 * 1024 * 1024;

            /// <summary>重连间隔（秒）。</summary>
            public int ReconnectDelaySeconds { get; set; } = 5;

            /// <summary>是否启用死信队列。</summary>
            public bool DeadLetterEnabled { get; set; } = true;
        }
    }
}
