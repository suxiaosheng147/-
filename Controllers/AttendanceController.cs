using DaHuaMachineDocking.Distribute;
using DahuaMachineDocking.WebApi.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 考勤（门禁记录）接口。每个接口均必须携带设备标识 DeviceSn，统一返回 OutputModel&lt;T&gt;。
    /// </summary>
    [Tags("考勤记录")]
    public class AttendanceController : DeviceApiControllerBase
    {
        public AttendanceController(DeviceManager devices, Settings settings, DeviceTaskQueue tasks)
            : base(devices, settings, tasks) { }

        /// <summary>
        /// 查询指定设备的门禁（考勤）记录；Report=true 时同时推送到事件回传地址。
        /// </summary>
        [HttpPost("query")]
        public async Task<OutputModel<AttendanceQueryResult>> Query([FromBody] QueryAttendanceRequest request)
        {
            if (!TryResolveDevice(request.DeviceSn, out var machine, out var error))
                return OutputModel.Fail<AttendanceQueryResult>(error!);

            if (request.EndTime <= request.StartTime)
                return OutputModel.Fail<AttendanceQueryResult>("结束时间必须大于开始时间");

            var records = QueryDoorRecord.Query(
                machine.lLoginID,
                request.StartTime,
                request.EndTime,
                Settings.PicturePath,
                Settings.PictureUrl);

            records ??= new List<Events>();

            if (request.Report)
            {
                foreach (var record in records)
                {
                    await PushAccessEvnet.Send(record, Settings, 1);
                }
            }

            var result = new AttendanceQueryResult
            {
                DeviceSn = machine.MachineSN,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                Count = records.Count,
                Reported = request.Report,
                Records = records
            };

            return OutputModel.Ok(result, $"查询到 {records.Count} 条记录");
        }
    }
}
