using DahuaMachineDocking.WebApi.Data.EventStore;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Models.EventStore
{
    /// <summary>已入库事件的查询条件（<c>GET /api/events</c>）</summary>
    public sealed class AcsEventQuery
    {
        /// <summary>按设备标识模糊匹配</summary>
        public string? DeviceId { get; set; }

        /// <summary>按门通道号精确匹配（<c>nChannelID</c>）</summary>
        public int? ChannelId { get; set; }

        /// <summary>按开门方式精确匹配（<c>emOpenMethod</c>：16 人脸 / 2 刷卡 / 1 密码 …）</summary>
        public int? OpenMethod { get; set; }

        /// <summary>按进出方向精确匹配（<c>emEventType</c>：0 未知 / 1 进 / 2 出）</summary>
        public int? Direction { get; set; }

        /// <summary>按刷卡结果精确匹配（<c>bStatus</c>：true 成功 / false 失败）</summary>
        public bool? Status { get; set; }

        /// <summary>按开门操作码精确匹配（<c>nErrorCode</c>）</summary>
        public int? ErrorCode { get; set; }

        /// <summary>按事件主类型精确匹配（1 报警 / 2 异常 / 3 操作 / 4 事件（报警主机）/ 5 门禁事件）</summary>
        public int? Major { get; set; }

        /// <summary>按事件次类型精确匹配</summary>
        public int? Minor { get; set; }

        /// <summary>按业务事件类型码模糊匹配（196893 / 198914 …）</summary>
        public string? EventType { get; set; }

        /// <summary>按来源精确匹配（Sdk / Reconcile / Manual）</summary>
        public string? Source { get; set; }

        /// <summary>按设备侧用户 ID 精确匹配（<c>szUserID</c>）</summary>
        public string? UserId { get; set; }

        /// <summary>按卡号精确匹配（<c>szCardNo</c> 原文）</summary>
        public string? CardNo { get; set; }

        /// <summary>事件时间下界（含）</summary>
        public DateTimeOffset? From { get; set; }

        /// <summary>事件时间上界（含）</summary>
        public DateTimeOffset? To { get; set; }

        /// <summary>报文原文关键字模糊匹配（数据量大时较慢）</summary>
        public string? Keyword { get; set; }

        /// <summary>最多返回条数（1~1000），默认 100</summary>
        public int Limit { get; set; } = 100;

        /// <summary>跳过的条数（分页）</summary>
        public int Offset { get; set; }

        /// <summary>是否返回报文原文（关闭可显著减小响应体）</summary>
        public bool IncludePayload { get; set; } = true;

        /// <summary>是否按事件时间升序（默认降序，最新在前）</summary>
        public bool OrderAscending { get; set; }
    }

    /// <summary>
    /// 一次批量写入的结果
    /// <para>
    /// <see cref="InsertedKeys"/> 给出本次<b>真正新增入库</b>的去重键，
    /// 消费端据此判断"这条事件是否需要转发给下游"——因重复被跳过的消息不再二次转发
    /// </para>
    /// </summary>
    public sealed class AcsEventWriteResult
    {
        /// <summary>真正新增的条数</summary>
        public int Inserted { get; }

        /// <summary>因重复被跳过的条数</summary>
        public int Skipped { get; }

        /// <summary>是否整体失败（库不可用等）</summary>
        public bool Failed { get; }

        /// <summary>失败原因</summary>
        public string? Error { get; }

        /// <summary>是否整体成功（未整体失败）</summary>
        public bool Success => !Failed;

        /// <summary>本次新增的去重键（供消费端判断是否转发）</summary>
        public HashSet<string>? InsertedKeys { get; }

        /// <param name="inserted">真正新增入库条数</param>
        /// <param name="skipped">重复跳过条数</param>
        /// <param name="success">本次写入是否整体成功（<c>true</c>=成功 / <c>false</c>=失败）</param>
        /// <param name="error">失败原因</param>
        /// <param name="insertedKeys">本次新增的去重键集合</param>
        public AcsEventWriteResult(int inserted, int skipped, bool success, string? error = null, HashSet<string>? insertedKeys = null)
        {
            Inserted = inserted;
            Skipped = skipped;
            Failed = !success;
            Error = error;
            InsertedKeys = insertedKeys;
        }
    }

    /// <summary>事件库统计（<c>GET /api/events/status</c> 的 <c>store</c> 段）</summary>
    public sealed class AcsEventStoreStatistics
    {
        /// <summary>事件库是否启用</summary>
        public bool Enabled { get; init; }

        /// <summary>数据库类型</summary>
        public string Provider { get; init; } = string.Empty;

        /// <summary>事件表名</summary>
        public string TableName { get; init; } = string.Empty;

        /// <summary>表结构是否就绪</summary>
        public bool SchemaReady { get; init; }

        /// <summary>表结构错误（未就绪时）</summary>
        public string? SchemaError { get; init; }

        /// <summary>累计入库条数</summary>
        public long Inserted { get; init; }

        /// <summary>累计重复跳过条数</summary>
        public long Duplicates { get; init; }

        /// <summary>累计写入失败条数</summary>
        public long Failed { get; init; }

        /// <summary>当前表内总行数</summary>
        public long? TotalRows { get; init; }

        /// <summary>最近一次入库时间</summary>
        public DateTimeOffset? LastStoredAt { get; init; }

        /// <summary>最近一次错误</summary>
        public string? LastError { get; init; }

        /// <summary>最近一次错误时间</summary>
        public DateTimeOffset? LastErrorAt { get; init; }
    }

    /// <summary>维度分布项</summary>
    public sealed record AcsEventFacetItem(string Value, long Count);

    /// <summary>维度分布（设备 / 来源 / 通道 / 开门方式 / 进出 / 失败操作码）</summary>
    public sealed class AcsEventFacets
    {
        /// <summary>按设备分布</summary>
        public List<AcsEventFacetItem> Devices { get; init; } = new();

        /// <summary>按来源分布</summary>
        public List<AcsEventFacetItem> Sources { get; init; } = new();

        /// <summary>按门通道分布（<c>nChannelID</c>）</summary>
        public List<AcsEventFacetItem> Channels { get; init; } = new();

        /// <summary>按开门方式分布（<c>emOpenMethod</c>）</summary>
        public List<AcsEventFacetItem> OpenMethods { get; init; } = new();

        /// <summary>按进出方向分布（<c>emEventType</c>）</summary>
        public List<AcsEventFacetItem> Directions { get; init; } = new();

        /// <summary>按事件主类型分布</summary>
        public List<AcsEventFacetItem> Majors { get; init; } = new();

        /// <summary>按事件次类型分布</summary>
        public List<AcsEventFacetItem> Minors { get; init; } = new();

        /// <summary>按开门操作码分布（仅失败事件）</summary>
        public List<AcsEventFacetItem> ErrorCodes { get; init; } = new();
    }

    /// <summary>对外输出的事件条目（字段按大华 <c>NET_DEV_EVENT_ACCESS_CTL_INFO</c> + 平台运营字段）</summary>
    public sealed class AcsEventRecordDto
    {
        /// <summary>主键</summary>
        public long Id { get; init; }

        /// <summary>设备标识</summary>
        public string DeviceId { get; init; } = string.Empty;

        /// <summary>来源（Sdk / Reconcile / Manual）</summary>
        public string Source { get; init; } = string.Empty;

        #region 大华设备原始字段

        /// <summary>门通道号（<c>nChannelID</c>）</summary>
        public int ChannelId { get; init; }

        /// <summary>门禁名称（<c>szName</c>）</summary>
        public string? ChannelName { get; init; }

        /// <summary>设备时间戳，毫秒（<c>PTS</c>）</summary>
        public double Pts { get; init; }

        /// <summary>设备事件时间（<c>UTC</c>，设备墙钟）</summary>
        public DateTimeOffset? UtcTime { get; init; }

        /// <summary>设备真实事件时间（<c>RealUTC</c>）</summary>
        public DateTimeOffset? RealUtcTime { get; init; }

        /// <summary>设备侧事件 ID（<c>nEventID</c>）</summary>
        public int DeviceEventId { get; init; }

        /// <summary>进出方向（<c>emEventType</c>：0 未知 / 1 进 / 2 出）</summary>
        public int Direction { get; init; }

        /// <summary>进出方向中文名</summary>
        public string? DirectionName { get; init; }

        /// <summary>刷卡结果（<c>bStatus</c>）</summary>
        public bool Status { get; init; }

        /// <summary>刷卡结果中文名（成功 / 失败）</summary>
        public string StatusName => Status ? "成功" : "失败";

        /// <summary>卡类型（<c>emCardType</c>）</summary>
        public int CardType { get; init; }

        /// <summary>开门方式（<c>emOpenMethod</c>）</summary>
        public int OpenMethod { get; init; }

        /// <summary>开门方式中文名</summary>
        public string? OpenMethodName { get; init; }

        /// <summary>卡号（<c>szCardNo</c>，设备原文）</summary>
        public string? CardNo { get; init; }

        /// <summary>门读卡器 ID（<c>szReaderID</c>）</summary>
        public string? ReaderId { get; init; }

        /// <summary>设备侧用户 ID（<c>szUserID</c>）</summary>
        public string? UserId { get; init; }

        /// <summary>设备抓拍地址（<c>szSnapURL</c>）</summary>
        public string? SnapUrl { get; init; }

        /// <summary>开门操作码（<c>nErrorCode</c>）</summary>
        public int ErrorCode { get; init; }

        /// <summary>开门操作码中文说明</summary>
        public string? ErrorMessage { get; init; }

        /// <summary>刷卡记录编号（<c>nPunchingRecNo</c>）</summary>
        public int PunchingRecNo { get; init; }

        /// <summary>抓图张数（<c>nNumbers</c>）</summary>
        public int PictureCount { get; init; }

        /// <summary>图片序号（<c>byImageIndex</c>）</summary>
        public int ImageIndex { get; init; }

        /// <summary>抓图标志位（<c>dwSnapFlagMask</c>）</summary>
        public long SnapFlagMask { get; init; }

        /// <summary>考勤状态（<c>emAttendanceState</c>）</summary>
        public int AttendanceState { get; init; }

        #endregion

        #region 平台运营字段

        /// <summary>事件主类型（1 报警 / 2 异常 / 3 操作 / 4 事件（报警主机）/ 5 门禁事件；0 未分类）</summary>
        public int Major { get; init; }

        /// <summary>事件主类型中文名</summary>
        public string? MajorName { get; init; }

        /// <summary>事件次类型（门禁事件：成功=开门方式 emOpenMethod，失败=错误码 nErrorCode；报警为报警类型码）</summary>
        public int Minor { get; init; }

        /// <summary>事件次类型中文名（门禁事件：成功按开门方式、失败按错误码解释；其它主类型为 null）</summary>
        public string? MinorName { get; init; }

        /// <summary>业务事件编号（= 下游 <c>eventId</c>）</summary>
        public string? EventSerialNo { get; init; }

        /// <summary>转发给下游的业务事件码（196893 / 198914）</summary>
        public string? EventType { get; init; }

        /// <summary>业务事件码中文名</summary>
        public string? EventTypeName { get; init; }

        /// <summary>事件时间（本地时间）</summary>
        public DateTimeOffset EventTime { get; init; }

        /// <summary>接收时间</summary>
        public DateTimeOffset ReceivedAt { get; init; }

        /// <summary>入库时间</summary>
        public DateTimeOffset StoredAt { get; init; }

        /// <summary>图片外链</summary>
        public string? PictureUrl { get; init; }

        /// <summary>平台落盘的图片文件名</summary>
        public List<string>? Pictures { get; init; }

        /// <summary>与 <see cref="Pictures"/> 一一对应的可访问 URL</summary>
        public List<string>? PictureUrls { get; init; }

        /// <summary>报文原文（<c>includePayload=false</c> 时为 null）</summary>
        public string? Payload { get; init; }

        /// <summary>转发给下游的报文原文（排障用）</summary>
        public string? ForwardPayload { get; init; }

        /// <summary>投递次数</summary>
        public int DeliveryAttempts { get; init; }

        #endregion

        /// <summary>把实体映射为 DTO</summary>
        public static AcsEventRecordDto From(AcsEventRecord record, string? pictureUrlPrefix, bool includePayload)
        {
            var pictures = ParsePictureFileNames(record.PictureFileNames);

            return new AcsEventRecordDto
            {
                Id = record.Id,
                DeviceId = record.DeviceId,
                Source = record.Source,

                ChannelId = record.ChannelId,
                ChannelName = record.ChannelName,
                Pts = record.Pts,
                UtcTime = record.UtcTime,
                RealUtcTime = record.RealUtcTime,
                DeviceEventId = record.DeviceEventId,
                Direction = record.Direction,
                DirectionName = AcsEventTypeDictionary.DescribeDirection(record.Direction),
                Status = record.Status,
                CardType = record.CardType,
                OpenMethod = record.OpenMethod,
                OpenMethodName = AccessControlOpenMethods.Describe(record.OpenMethod),
                CardNo = record.CardNo,
                ReaderId = record.ReaderId,
                UserId = record.UserId,
                SnapUrl = record.SnapUrl,
                ErrorCode = record.ErrorCode,
                ErrorMessage = AccessControlErrorCodes.Describe(record.ErrorCode),
                PunchingRecNo = record.PunchingRecNo,
                PictureCount = record.PictureCount,
                ImageIndex = record.ImageIndex,
                SnapFlagMask = record.SnapFlagMask,
                AttendanceState = record.AttendanceState,

                Major = record.Major,
                MajorName = AcsEventTypeDictionary.DescribeMajor(record.Major),
                Minor = record.Minor,
                // 门禁事件：成功时 Minor 是开门方式，失败时是错误码；按 Status 选对应码表解释
                MinorName = record.Major == 5
                    ? (record.Status
                        ? AccessControlOpenMethods.Describe(record.Minor)
                        : AccessControlErrorCodes.Describe(record.Minor))
                    : null,
                EventSerialNo = record.EventSerialNo,
                EventType = record.EventType,
                // 业务码 196893 按"认证方式=人脸"编出来，失败事件也用它（下游协议不变），
                // 所以显示名必须结合 bStatus，否则陌生人刷脸会显示"人脸认证通过"
                EventTypeName = record.Status
                    ? AcsEventTypeDictionary.DescribeEventType(record.EventType)
                        ?? AccessControlOpenMethods.Describe(record.OpenMethod)
                    : FailureLabel(record.OpenMethod),
                EventTime = record.EventTime,
                ReceivedAt = record.ReceivedAt,
                StoredAt = record.StoredAt,
                PictureUrl = record.PictureUrl,
                Pictures = pictures,
                PictureUrls = BuildPictureUrls(record, pictures, pictureUrlPrefix),
                Payload = includePayload ? record.Payload : null,
                ForwardPayload = includePayload ? record.ForwardPayload : null,
                DeliveryAttempts = record.DeliveryAttempts,
            };
        }

        /// <summary>失败事件的显示名（按开门方式给出"人脸/刷卡/认证失败"）</summary>
        private static string FailureLabel(int openMethod) => AccessControlOpenMethods.Classify(openMethod) switch
        {
            AccessControlMethodKind.Face => "人脸认证失败",
            AccessControlMethodKind.Card => "刷卡认证失败",
            AccessControlMethodKind.Password => "密码认证失败",
            AccessControlMethodKind.Fingerprint => "指纹认证失败",
            AccessControlMethodKind.QrCode => "二维码认证失败",
            _ => "认证失败",
        };

        /// <summary>图片文件名清单（JSON 数组文本 → 字符串列表）</summary>
        public static List<string>? ParsePictureFileNames(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                var names = JsonSerializer.Deserialize<List<string>>(json);
                return names is { Count: > 0 } ? names : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// 拼每张图的可访问 URL。
        /// <para>
        /// 记录里已存有转发时算好的完整地址（<c>Dahua:Device:PictureUrl</c> + <c>{图片目录}/{设备}/{yyyyMMdd}/{文件名}</c>）时直接复用，
        /// 避免前缀配置与磁盘目录不一致时拼出 404；没有时（如手工补录带图）才按前缀拼
        /// </para>
        /// </summary>
        private static List<string>? BuildPictureUrls(AcsEventRecord record, List<string>? names, string? prefix)
        {
            if (names is not { Count: > 0 })
            {
                return null;
            }

            var urls = new List<string>(names.Count);

            for (var i = 0; i < names.Count; i++)
            {
                var stored = i == 0 ? record.PictureUrl : null;

                urls.Add(string.IsNullOrWhiteSpace(stored)
                    ? BuildPictureUrl(prefix, record.DeviceId, record.EventTime, names[i])
                    : stored!);
            }

            return urls;
        }

        /// <summary>
        /// 拼图片访问地址。
        /// <para>
        /// 前缀留空时用平台端点 <c>/api/events/pictures/{文件名}</c>（按文件名递归找）；
        /// 配了图片服务器根地址（<c>Dahua:Device:PictureUrl</c>）时按 <c>{设备}/{yyyyMMdd}/{文件名}</c> 拼，
        /// 若服务器根下还有一级图片目录，把 <c>Dahua:EventStore:PictureUrlPrefix</c> 配到该目录即可
        /// </para>
        /// </summary>
        public static string BuildPictureUrl(string? prefix, string? deviceId, DateTimeOffset eventTime, string fileName)
        {
            var root = string.IsNullOrWhiteSpace(prefix) ? "/api/events/pictures" : prefix.Trim().TrimEnd('/');

            if (root.EndsWith("/api/events/pictures", StringComparison.OrdinalIgnoreCase))
            {
                return $"{root}/{Uri.EscapeDataString(fileName)}";
            }

            var device = Uri.EscapeDataString(deviceId ?? string.Empty);
            return $"{root}/{device}/{eventTime:yyyyMMdd}/{Uri.EscapeDataString(fileName)}";
        }
    }

    /// <summary>手工补录请求（<c>POST /api/events/manual</c>）</summary>
    public sealed class AcsManualEventRequest
    {
        /// <summary>设备标识</summary>
        public string DeviceId { get; set; } = string.Empty;

        /// <summary>事件时间（缺省 = 当前时间）</summary>
        public DateTimeOffset? EventTime { get; set; }

        /// <summary>设备侧用户 ID</summary>
        public string? UserId { get; set; }

        /// <summary>卡号（设备原文）</summary>
        public string? CardNo { get; set; }

        /// <summary>门通道号</summary>
        public int? ChannelId { get; set; }

        /// <summary>开门方式（<c>emOpenMethod</c>）</summary>
        public int? OpenMethod { get; set; }

        /// <summary>刷卡结果（<c>bStatus</c>）</summary>
        public bool? Status { get; set; }

        /// <summary>开门操作码（<c>nErrorCode</c>）</summary>
        public int? ErrorCode { get; set; }

        /// <summary>事件主类型（1 报警 / 2 异常 / 3 操作 / 4 事件（报警主机）/ 5 门禁事件；缺省 5）</summary>
        public int? Major { get; set; }

        /// <summary>事件次类型（门禁事件为大华 emOpenMethod 原值如 16 人脸 / 2 刷卡；缺省按开门方式推断）</summary>
        public int? Minor { get; set; }

        /// <summary>业务事件码（196893 / 198914）</summary>
        public string? EventType { get; set; }

        /// <summary>报文原文（可选）</summary>
        public string? Payload { get; set; }

        /// <summary>转发报文原文（可选）</summary>
        public string? ForwardPayload { get; set; }

        /// <summary>抓拍图文件名（可选）</summary>
        public string? PictureFileName { get; set; }

        /// <summary>是否允许写入重复行（跳过去重）</summary>
        public bool Force { get; set; }
    }

    /// <summary>手工补录结果</summary>
    public sealed class AcsManualEventResult
    {
        /// <summary>收到的条数</summary>
        public int Received { get; init; }

        /// <summary>入库条数（直入库模式）</summary>
        public int Inserted { get; init; }

        /// <summary>重复跳过条数（直入库模式）</summary>
        public int Skipped { get; init; }

        /// <summary>是否已投递到队列（默认走管道）</summary>
        public bool Queued { get; init; }

        /// <summary>错误说明（部分投递失败时）</summary>
        public string? Error { get; init; }
    }
}
