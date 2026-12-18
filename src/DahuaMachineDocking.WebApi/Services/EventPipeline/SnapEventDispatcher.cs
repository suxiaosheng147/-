using DahuaMachineDocking.Sdk;
using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.Sdk;
using System.Globalization;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{

    /// <summary>
    /// 抓拍事件派发器：把一条"设备原始事件（info + pic）"处理成事件管道能消费的形态
    /// —— 抓拍图落最终目录 → 组装 <c>Events</c> → 带上结构体原始报文投递事件管道
    ///
    /// <para>
    /// 这是 SDK 实时回调进入事件管道的<b>唯一</b>出口（<see cref="SnapEventIngestService"/> 的后台线程调用）：
    /// 投递成功后由队列消费者完成入库与转发下游，此处不做任何暂存。
    /// </para>
    /// </summary>
    public sealed class SnapEventDispatcher
    {
        private readonly Settings _settings;
        private readonly AcsEventPublisher _publisher;
        private readonly ILogger<SnapEventDispatcher> _logger;

        public SnapEventDispatcher(
            Settings settings,
            AcsEventPublisher publisher,
            ILogger<SnapEventDispatcher> logger)
        {
            _settings = settings;
            _publisher = publisher;
            _logger = logger;
        }

        /// <summary>
        /// 处理一条抓拍事件：保存图片 → 组装 <c>Events</c> → 投递事件管道
        /// （队列 → 消费者 → 入库 + 转发下游）
        /// </summary>
        public void Dispatch(string machineSn, SnapEventRawInfo info, byte[]? pic, DateTime shuaTime)
        {
            try
            {
                // 卡号（设备上报为 16 进制原文）
                string cardNo = "";
                if (!string.IsNullOrWhiteSpace(info.CardNo))
                {
                    try { cardNo = long.Parse(info.CardNo, NumberStyles.HexNumber).ToString(); }
                    catch { cardNo = info.CardNo; }
                }

                // 用户类型解析（UserID 可能带 "-设备SN" 后缀，只取前缀部分）
                int userType = 0, userId = 0;
                if (!string.IsNullOrEmpty(info.UserId))
                {
                    var uid = info.UserId;
                    int dash = uid.IndexOf('-');

                    if (dash > 0)
                    {
                        uid = uid[..dash];
                    }

                    if (uid.StartsWith("10")) { userType = 1; int.TryParse(uid[2..], out userId); }
                    else if (uid.StartsWith("20")) { userType = 2; int.TryParse(uid[2..], out userId); }
                    else if (uid.StartsWith("30")) { userType = 3; int.TryParse(uid[2..], out userId); }
                }

                string eventId = $"{machineSn}_{userType}_{userId}_{shuaTime:yyyyMMddHHmmss}";
                string picPath = "";
                string picUrl = "";

                // 保存抓拍图到最终目录；图片失败不丢事件（按"无图事件"入库/转发，只记警告）
                if (pic != null && pic.Length > 0 && !string.IsNullOrWhiteSpace(_settings.PicturePath))
                {
                    try
                    {
                        string dateDir = shuaTime.ToString("yyyyMMdd");
                        string baseDir = Path.Combine(_settings.PicturePath, machineSn, dateDir);
                        Directory.CreateDirectory(baseDir);

                        picPath = Path.Combine(baseDir, $"{eventId}.jpg");
                        string relativePath = Common.RemoveDriveLetter(picPath);
                        picUrl = _settings.PictureUrl + relativePath.Replace('\\', '/');

                        Common.SaveImageFromBytes(pic, picPath);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(
                            ex, "抓拍图保存失败（设备 {DeviceSn}，事件 {EventId}），按无图事件投递", machineSn, eventId);
                        picPath = "";
                        picUrl = "";
                    }
                }

                var events = new Events
                {
                    eventId = eventId,
                    data = new ExtData
                    {
                        ExtEventCardNo = info.CardNo,
                        ExtEventPersonNo = userId.ToString(),
                        ExtEventPicture = picPath,
                        ExtEventPictureURL = picUrl,
                        Time = shuaTime.ToString("yyyy-MM-dd HH:mm:ss"),
                        UserType = userType,
                        // 设备侧的刷卡/认证结果：true 成功、false 失败（失败事件也会入库）
                        ExtEventResult = info.Status,
                        // 失败原因：0x00 没有错误时不输出（保持成功事件报文与原有结构一致）
                        ExtEventErrorCode = info.ErrorCode == 0 ? null : info.ErrorCode,
                        ExtEventErrorMessage = AccessControlErrorCodes.Describe(info.ErrorCode),
                        // 大华开门方式：认证方式以设备上报为准（不再按"有没有图"猜测）
                        ExtEventOpenMethod = info.OpenMethod == 0 ? null : info.OpenMethod,
                        ExtEventOpenMethodName = AccessControlOpenMethods.Describe(info.OpenMethod)
                    },
                    srcParentIndex = machineSn,
                    srcName = machineSn,
                    srcType = "大华人脸机",
                    // 平台业务事件码按开门方式判定：人脸类 → 196893，其余 → 198914
                    eventType = AccessControlOpenMethods.IsFace(info.OpenMethod) ? "196893" : "198914",
                    happenTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                };

                if (!info.Status)
                {
                    LogHelper.Info(
                        $"门禁事件（未通过）入库：设备 {machineSn}，用户 {userType}-{userId}，卡号 {cardNo}，方式 {AccessControlOpenMethods.Describe(info.OpenMethod) ?? "未知"}，时间 {events.data.Time}，原因 {AccessControlErrorCodes.Format(info.ErrorCode)}");
                }

                // 投递到事件管道（队列 → 消费者 → 入库 + 转发下游），不阻塞调用线程；
                // 快照已在回调入口投影为业务模型，直接作为原始报文入管道
                _publisher.Publish(AcsEventEnvelope.FromEvents(
                    events,
                    AcsEventRecordFactory.SourceSdk,
                    info));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "抓拍事件派发失败：设备 {DeviceSn}", machineSn);
                LogHelper.Error("上传抓拍数据异常：", ex);
            }
        }
    }
}
