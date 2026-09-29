using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 设备消息任务执行器：按任务类型把请求参数下发到指定设备。
    /// </summary>
    public sealed class DeviceTaskExecutor
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly DeviceManager _devices;
        private readonly Settings _settings;
        private readonly ILogger<DeviceTaskExecutor> _logger;

        public DeviceTaskExecutor(DeviceManager devices, Settings settings, ILogger<DeviceTaskExecutor> logger)
        {
            _devices = devices;
            _settings = settings;
            _logger = logger;
        }

        /// <summary>
        /// 执行结果
        /// </summary>
        public sealed class ExecutionResult
        {
            /// <summary>是否成功</summary>
            public bool Success { get; init; }

            /// <summary>结果说明</summary>
            public string Message { get; init; } = string.Empty;

            /// <summary>结果明细（<see cref="TaskResultData"/> 或明细错误列表）</summary>
            public object? Data { get; init; }

            /// <summary>构造成功结果</summary>
            public static ExecutionResult Ok(string message, object? data = null)
                => new() { Success = true, Message = message, Data = data };

            /// <summary>构造失败结果</summary>
            public static ExecutionResult Fail(string message, object? data = null)
                => new() { Success = false, Message = message, Data = data };
        }

        public Task<ExecutionResult> ExecuteAsync(DeviceTask task, CancellationToken cancellationToken)
        {
            // SDK 调用前守卫：任务是异步执行的，入队时在线不代表执行时仍然在线
            if (!_devices.EnsureOnline(task.DeviceSn, out var machine, out var offlineReason))
            {
                _logger.LogWarning("任务 {TaskId}（{TaskType}）跳过执行：{Reason}", task.TaskId, task.TaskType, offlineReason);
                return Task.FromResult(ExecutionResult.Fail(offlineReason));
            }

            try
            {
                return task.TaskType switch
                {
                    DeviceTaskType.PersonIssue => IssuePersonAsync(machine, task, cancellationToken),
                    DeviceTaskType.PersonDelete => Task.FromResult(DeletePerson(machine, task)),
                    DeviceTaskType.PersonPermission => Task.FromResult(SetPersonPermission(machine, task)),
                    DeviceTaskType.CardIssue => Task.FromResult(IssueCard(machine, task)),
                    DeviceTaskType.CardDelete => Task.FromResult(DeleteCard(machine, task)),
                    DeviceTaskType.FaceIssue => IssueFaceAsync(machine, task, cancellationToken),
                    DeviceTaskType.FaceDelete => Task.FromResult(DeleteFace(machine, task)),
                    DeviceTaskType.DoorSetTime => Task.FromResult(SetDoorTime(machine, task)),
                    DeviceTaskType.WeekScheduleSet => Task.FromResult(SetWeekSchedule(machine, task)),
                    DeviceTaskType.HolidaySet => Task.FromResult(SetHoliday(machine, task)),
                    DeviceTaskType.DeviceInit => InitDeviceAsync(machine, task),
                    _ => Task.FromResult(ExecutionResult.Fail($"不支持的任务类型：{task.TaskType}"))
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "任务 {TaskId}（{TaskType}）执行异常", task.TaskId, task.TaskType);
                return Task.FromResult(ExecutionResult.Fail($"执行异常：{ex.Message}"));
            }
        }

        private T Deserialize<T>(DeviceTask task) where T : new()
        {
            if (string.IsNullOrWhiteSpace(task.PayloadJson))
                return new T();

            return JsonSerializer.Deserialize<T>(task.PayloadJson, JsonOptions) ?? new T();
        }

        #region 各类型任务

        /// <summary>
        /// 修改人员门权限（门序号 / 开门时段 / 假日计划 / 首卡权限）
        /// </summary>
        private ExecutionResult SetPersonPermission(im_machine machine, DeviceTask task)
        {
            var request = Deserialize<SetPersonPermissionRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            var permission = new PersonPermission
            {
                PersonId = request.PersonId,
                Name = request.PersonName,
                Doors = request.Doors ?? new List<int>(),
                TimeSections = request.TimeSections ?? new List<int>(),
                SpecialDays = request.SpecialDays ?? new List<int>(),
                FirstEnterDoors = request.FirstEnterDoors ?? new List<int>(),
                ValidBeginTime = request.ValidBeginTime,
                ValidEndTime = request.ValidEndTime,
            };

            var (success, errorStr) = SyncInformation.SetPersonPermission(machine, prefix, permission);

            return success
                ? ExecutionResult.Ok("人员门权限修改成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    Doors = request.Doors
                })
                : ExecutionResult.Fail($"人员门权限修改失败：{errorStr}");
        }

        private async Task<ExecutionResult> IssuePersonAsync(im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<IssuePersonRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            // 仅下发人员基本信息：卡走 /api/v1/card/issue，人脸走 /api/v1/face/issue
            var person = PersonDataMapper.FromIssueRequest(request);

            var (success, errors) = SyncInformation.AddPersonInfo(machine, prefix, person);

            return success
                ? ExecutionResult.Ok("人员下发成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = $"{prefix}{request.PersonId}-{machine.MachineSN}",
                    Errors = errors
                })
                : ExecutionResult.Fail("人员下发失败", errors);
        }

        private ExecutionResult DeletePerson(im_machine machine, DeviceTask task)
        {
            var request = Deserialize<DeletePersonRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            var person = PersonDataMapper.FromDeleteRequest(request);
            var errors = new List<returnErrorModel>();

            bool success = SyncInformation.DeletePerson(machine, prefix, person, ref errors);

            return success
                ? ExecutionResult.Ok("人员删除成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = $"{prefix}{request.PersonId}-{machine.MachineSN}"
                })
                : ExecutionResult.Fail("人员删除失败", errors);
        }

        private ExecutionResult IssueCard(im_machine machine, DeviceTask task)
        {
            var request = Deserialize<IssueCardRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var (success, errorStr) = SetPersonCard.Add(machine.lLoginID, request.CardId, szUserId);

            return success
                ? ExecutionResult.Ok("卡下发成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    CardId = request.CardId,
                    UserId = szUserId
                })
                : ExecutionResult.Fail($"卡下发失败：{errorStr}");
        }

        private ExecutionResult DeleteCard(im_machine machine, DeviceTask task)
        {
            var request = Deserialize<DeleteCardRequest>(task);
            var (success, errorStr) = SetPersonCard.Del(machine.lLoginID, request.CardId);

            return success
                ? ExecutionResult.Ok("卡删除成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    CardId = request.CardId
                })
                : ExecutionResult.Fail($"卡删除失败：{errorStr}");
        }

        private async Task<ExecutionResult> IssueFaceAsync(im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<IssueFaceRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var (success, errorMessage) = await SetPersonFace.AddFaceAsync(machine.lLoginID, szUserId, request.PhotoUrl);

            return success
                ? ExecutionResult.Ok("人脸下发成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = szUserId
                })
                : ExecutionResult.Fail($"人脸下发失败：{errorMessage}");
        }

        private ExecutionResult DeleteFace(im_machine machine, DeviceTask task)
        {
            var request = Deserialize<DeleteFaceRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var (success, errorMessage) = SetPersonFace.DeleteFace(machine.lLoginID, szUserId);

            return success
                ? ExecutionResult.Ok("人脸删除成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = szUserId
                })
                : ExecutionResult.Fail($"人脸删除失败：{errorMessage}");
        }

        private ExecutionResult SetDoorTime(im_machine machine, DeviceTask task)
        {
            var request = Deserialize<SetDoorTimeRequest>(task);

            var doorData = new DoorData
            {
                groupID = request.GroupId,
                method = request.Method,
                name = request.Name ?? string.Empty,
                fromTime1 = request.FromTime1 ?? string.Empty,
                toTime1 = request.ToTime1 ?? string.Empty,
                fromTime2 = request.FromTime2 ?? string.Empty,
                toTime2 = request.ToTime2 ?? string.Empty,
                fromTime3 = request.FromTime3 ?? string.Empty,
                toTime3 = request.ToTime3 ?? string.Empty,
                fromTime4 = request.FromTime4 ?? string.Empty,
                toTime4 = request.ToTime4 ?? string.Empty,
                TimePeriods = request.TimePeriods,
                HolidayGroupDatas = request.HolidayGroupDatas,
            };

            bool success = SetDoor.SetTime(machine.lLoginID, doorData);

            return success
                ? ExecutionResult.Ok("门禁时段设置成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    GroupId = request.GroupId
                })
                : ExecutionResult.Fail("门禁时段设置失败");
        }

        /// <summary>
        /// 设置周计划（门禁时间计划模板）
        /// </summary>
        private ExecutionResult SetWeekSchedule(im_machine machine, DeviceTask task)
        {
            var request = Deserialize<SetWeekScheduleRequest>(task);

            bool success = SetSchedule.SetWeekSchedule(machine.lLoginID, request, out string error);

            return success
                ? ExecutionResult.Ok("周计划设置成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    GroupId = request.Index
                })
                : ExecutionResult.Fail($"周计划设置失败：{error}");
        }

        /// <summary>
        /// 设置假日组 + 假日计划
        /// </summary>
        private ExecutionResult SetHoliday(im_machine machine, DeviceTask task)
        {
            var request = Deserialize<SetHolidayRequest>(task);

            bool success = DaHuaMachineDocking.Distribute.SetHoliday.SetHolidayConfig(machine.lLoginID, request, out string error);

            return success
                ? ExecutionResult.Ok("假日组与假日计划设置成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    GroupId = request.GroupIndex
                })
                : ExecutionResult.Fail($"假日组与假日计划设置失败：{error}");
        }

        private async Task<ExecutionResult> InitDeviceAsync(im_machine machine, DeviceTask task)
        {
            bool success = await SyncInformation.AllInit(machine, _settings);

            return success
                ? ExecutionResult.Ok("设备初始化成功", new TaskResultData { DeviceSn = machine.MachineSN })
                : ExecutionResult.Fail("设备初始化失败");
        }

        #endregion
    }
}
