using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 设备消息任务执行器：按任务类型把请求参数下发到指定设备。
    ///
    /// <para>
    /// P1 起所有设备调用统一走 <see cref="IDeviceOperations"/>（按设备串行、超时、错误分类），
    /// 不再直接拼 <c>loginID</c> 调 SDK；<b>请求参数与设备报文不变</b>。
    /// </para>
    /// </summary>
    public sealed class DeviceTaskExecutor
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly DeviceManager _devices;
        private readonly IDeviceOperations _operations;
        private readonly ILogger<DeviceTaskExecutor> _logger;

        public DeviceTaskExecutor(
            DeviceManager devices,
            IDeviceOperations operations,
            ILogger<DeviceTaskExecutor> logger)
        {
            _devices = devices;
            _operations = operations;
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

            /// <summary>
            /// 是否属于可重试的临时性失败（设备离线、SDK 超时等）：
            /// Worker 会按 <c>MaxAttempts</c> 退避重试，超限才置为失败。
            /// </summary>
            public bool Retryable { get; init; }

            /// <summary>构造成功结果</summary>
            public static ExecutionResult Ok(string message, object? data = null)
                => new() { Success = true, Message = message, Data = data };

            /// <summary>构造失败结果（未显式指定时按错误文本分类是否可重试）。</summary>
            public static ExecutionResult Fail(string message, object? data = null, bool? retryable = null)
                => new()
                {
                    Success = false,
                    Message = message,
                    Data = data,
                    Retryable = retryable ?? SdkErrorCatalog.IsRetryable(message),
                };
        }

        public Task<ExecutionResult> ExecuteAsync(DeviceTask task, CancellationToken cancellationToken)
        {
            // SDK 调用前守卫：任务是异步执行的，入队时在线不代表执行时仍然在线
            if (!_devices.EnsureOnline(task.DeviceSn, out var machine, out var offlineReason))
            {
                _logger.LogWarning("任务 {TaskId}（{TaskType}）跳过执行：{Reason}", task.TaskId, task.TaskType, offlineReason);
                // 设备离线属于可重试：交给 Worker 退避重试，而不是直接判失败
                return Task.FromResult(ExecutionResult.Fail(offlineReason, retryable: true));
            }

            try
            {
                return task.TaskType switch
                {
                    DeviceTaskType.PersonIssue => IssuePersonAsync(machine, task, cancellationToken),
                    DeviceTaskType.PersonDelete => DeletePersonAsync(machine, task, cancellationToken),
                    DeviceTaskType.PersonPermission => SetPersonPermissionAsync(machine, task, cancellationToken),
                    DeviceTaskType.CardIssue => IssueCardAsync(machine, task, cancellationToken),
                    DeviceTaskType.CardDelete => DeleteCardAsync(machine, task, cancellationToken),
                    DeviceTaskType.FaceIssue => IssueFaceAsync(machine, task, cancellationToken),
                    DeviceTaskType.FaceDelete => DeleteFaceAsync(machine, task, cancellationToken),
                    DeviceTaskType.DoorSetTime => SetDoorTimeAsync(machine, task, cancellationToken),
                    DeviceTaskType.WeekScheduleSet => SetWeekScheduleAsync(machine, task, cancellationToken),
                    DeviceTaskType.HolidaySet => SetHolidayAsync(machine, task, cancellationToken),
                    DeviceTaskType.DeviceInit => InitDeviceAsync(machine, task, cancellationToken),
                    DeviceTaskType.PersonBatch => IssuePersonBatchAsync(machine, task, cancellationToken),
                    DeviceTaskType.CardBatch => IssueCardBatchAsync(machine, task, cancellationToken),
                    DeviceTaskType.FaceBatch => IssueFaceBatchAsync(machine, task, cancellationToken),
                    DeviceTaskType.PlatformPersonSync => PlatformPersonSyncAsync(machine, task, cancellationToken),
                    DeviceTaskType.PlatformAuthPersonSync => PlatformAuthPersonSyncAsync(machine, task, cancellationToken),
                    DeviceTaskType.PlatformDoorSync => PlatformDoorSyncAsync(machine, task, cancellationToken),
                    DeviceTaskType.PlatformLeaveSync => PlatformLeaveSyncAsync(machine, task, cancellationToken),
                    _ => Task.FromResult(ExecutionResult.Fail($"不支持的任务类型：{task.TaskType}"))
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "任务 {TaskId}（{TaskType}）执行异常", task.TaskId, task.TaskType);
                return Task.FromResult(ExecutionResult.Fail($"执行异常：{ex.Message}", retryable: true));
            }
        }

        private T Deserialize<T>(DeviceTask task) where T : new()
        {
            if (string.IsNullOrWhiteSpace(task.PayloadJson))
                return new T();

            return JsonSerializer.Deserialize<T>(task.PayloadJson, JsonOptions) ?? new T();
        }

        #region 各类型任务

        #region 队列模式（平台同步）

        /// <summary>普通同步人员：增 / 改 / 删（含卡与人脸），逻辑与直发模式同一套实现。</summary>
        private async Task<ExecutionResult> PlatformPersonSyncAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var payload = Deserialize<PlatformPersonPayload>(task);

            if (payload.Person == null)
            {
                return ExecutionResult.Fail("人员同步任务缺少人员数据", retryable: false);
            }

            var result = await _operations.SyncPlatformPersonAsync(
                machine, payload.Prefix, payload.Person, payload.Method, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok(result.Message ?? "人员同步成功")
                : ExecutionResult.Fail(result.Message ?? "人员同步失败", retryable: result.Retryable);
        }

        /// <summary>认证规则人员：增 / 改走 AddPersonAsync，删除走 DeletePerson（与直发模式一致）。</summary>
        private async Task<ExecutionResult> PlatformAuthPersonSyncAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var payload = Deserialize<PlatformAuthPersonPayload>(task);

            if (payload.Person == null)
            {
                return ExecutionResult.Fail("人员同步任务缺少人员数据", retryable: false);
            }

            if (payload.Person.Method == (int)PersonMethod.Delete)
            {
                var deleted = await _operations.SyncPlatformAuthPersonDeleteAsync(
                    machine, payload.Person, cancellationToken);

                return deleted.Success
                    ? ExecutionResult.Ok(deleted.Message ?? "人员删除成功")
                    : ExecutionResult.Fail(deleted.Message ?? "人员删除失败", retryable: deleted.Retryable);
            }

            var result = await _operations.SyncPlatformAuthPersonAsync(machine, payload.Person, cancellationToken);

            if (!result.Success)
            {
                return ExecutionResult.Fail(result.Message ?? "人员同步失败", retryable: result.Retryable);
            }

            // 明细随结果落库：回执任务的 PutSyncPersonData 需要人员 / 卡 / 人脸三段结果
            var detail = result.Data!;

            return detail.Success
                ? ExecutionResult.Ok("人员同步成功", detail)
                : ExecutionResult.Fail("人员同步失败", detail, retryable: false);
        }

        /// <summary>门禁：普通同步与认证规则共用，凭 payload 的 AuthRule 区分实现。</summary>
        private async Task<ExecutionResult> PlatformDoorSyncAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var payload = Deserialize<PlatformDoorPayload>(task);

            if (payload.AuthRule)
            {
                var authRuleDoor = payload.AuthRuleDoor;

                if (authRuleDoor == null)
                {
                    return ExecutionResult.Fail("门禁同步任务缺少门禁数据", retryable: false);
                }

                var result = await _operations.SyncPlatformAuthDoorAsync(
                    machine, authRuleDoor, authRuleDoor.Method == 3, cancellationToken);

                return result.Success
                    ? ExecutionResult.Ok(result.Message ?? "门禁同步成功")
                    : ExecutionResult.Fail(result.Message ?? "门禁同步失败", retryable: result.Retryable);
            }

            var door = payload.Door;

            if (door == null)
            {
                return ExecutionResult.Fail("门禁同步任务缺少门禁数据", retryable: false);
            }

            var normalResult = await _operations.SyncPlatformDoorAsync(
                machine, door, door.method == 3, cancellationToken);

            return normalResult.Success
                ? ExecutionResult.Ok(normalResult.Message ?? "门禁同步成功")
                : ExecutionResult.Fail(normalResult.Message ?? "门禁同步失败", retryable: normalResult.Retryable);
        }

        /// <summary>请假：设置与恢复都是写人员有效期。</summary>
        private async Task<ExecutionResult> PlatformLeaveSyncAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var payload = Deserialize<PlatformLeavePayload>(task);

            if (payload.Person == null || string.IsNullOrWhiteSpace(payload.UserId))
            {
                return ExecutionResult.Fail("请假同步任务缺少人员数据", retryable: false);
            }

            var result = await _operations.SyncPlatformLeaveAsync(
                machine, payload.Person, payload.UserId, cancellationToken);

            string defaultMessage = payload.Reset ? "请假恢复成功" : "请假下发成功";

            return result.Success
                ? ExecutionResult.Ok(result.Message ?? defaultMessage)
                : ExecutionResult.Fail(result.Message ?? "请假下发失败", retryable: result.Retryable);
        }

        #endregion

        /// <summary>
        /// 修改人员门权限（门序号 / 开门时段 / 假日计划 / 首卡权限）
        /// </summary>
        private async Task<ExecutionResult> SetPersonPermissionAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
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

            var result = await _operations.SetPersonPermissionAsync(machine, prefix, permission, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("人员门权限修改成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    Doors = request.Doors
                })
                : ExecutionResult.Fail($"人员门权限修改失败：{result.Message}", retryable: result.Retryable);
        }

        private async Task<ExecutionResult> IssuePersonAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<IssuePersonRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            // 仅下发人员基本信息：卡走 /api/access-control/cards/issue，人脸走 /api/access-control/faces/issue
            var person = PersonDataMapper.FromIssueRequest(request);

            var result = await _operations.IssuePersonAsync(machine, prefix, person, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("人员下发成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = $"{prefix}{request.PersonId}-{machine.MachineSN}",
                    Errors = result.Data
                })
                : ExecutionResult.Fail($"人员下发失败：{result.Message}", result.Data, result.Retryable);
        }

        private async Task<ExecutionResult> DeletePersonAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<DeletePersonRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            var person = PersonDataMapper.FromDeleteRequest(request);

            var result = await _operations.DeletePersonAsync(machine, prefix, person, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("人员删除成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = $"{prefix}{request.PersonId}-{machine.MachineSN}"
                })
                : ExecutionResult.Fail($"人员删除失败：{result.Message}", result.Data, result.Retryable);
        }

        private async Task<ExecutionResult> IssueCardAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<IssueCardRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var result = await _operations.IssueCardAsync(machine, request.CardId, szUserId, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("卡下发成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    CardId = request.CardId,
                    UserId = szUserId
                })
                : ExecutionResult.Fail($"卡下发失败：{result.Message}", retryable: result.Retryable);
        }

        private async Task<ExecutionResult> DeleteCardAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<DeleteCardRequest>(task);

            var result = await _operations.DeleteCardAsync(machine, request.CardId, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("卡删除成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    CardId = request.CardId
                })
                : ExecutionResult.Fail($"卡删除失败：{result.Message}", retryable: result.Retryable);
        }

        private async Task<ExecutionResult> IssueFaceAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<IssueFaceRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var result = await _operations.IssueFaceAsync(machine, szUserId, request.PhotoUrl, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("人脸下发成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = szUserId
                })
                : ExecutionResult.Fail($"人脸下发失败：{result.Message}", retryable: result.Retryable);
        }

        private async Task<ExecutionResult> DeleteFaceAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<DeleteFaceRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var result = await _operations.DeleteFaceAsync(machine, szUserId, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("人脸删除成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = szUserId
                })
                : ExecutionResult.Fail($"人脸删除失败：{result.Message}", retryable: result.Retryable);
        }

        private async Task<ExecutionResult> SetDoorTimeAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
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

            var result = await _operations.SetDoorTimeAsync(machine, doorData, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("门禁时段设置成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    GroupId = request.GroupId
                })
                : ExecutionResult.Fail($"门禁时段设置失败：{result.Message}", retryable: result.Retryable);
        }

        /// <summary>
        /// 设置周计划（门禁时间计划模板）
        /// </summary>
        private async Task<ExecutionResult> SetWeekScheduleAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<SetWeekScheduleRequest>(task);

            var result = await _operations.SetWeekScheduleAsync(machine, request, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("周计划设置成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    GroupId = request.Index
                })
                : ExecutionResult.Fail($"周计划设置失败：{result.Message}", retryable: result.Retryable);
        }

        /// <summary>
        /// 设置假日组 + 假日计划
        /// </summary>
        private async Task<ExecutionResult> SetHolidayAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<SetHolidayRequest>(task);

            var result = await _operations.SetHolidayAsync(machine, request, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("假日组与假日计划设置成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    GroupId = request.GroupIndex
                })
                : ExecutionResult.Fail($"假日组与假日计划设置失败：{result.Message}", retryable: result.Retryable);
        }

        /// <summary>
        /// 人员批量下发：逐条调用门面（每台设备串行），聚合成功/失败明细。
        /// </summary>
        private async Task<ExecutionResult> IssuePersonBatchAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<PersonBatchIssueRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            var details = new List<BatchItemResult>(request.Items.Count);
            var succeeded = 0;

            foreach (var item in request.Items)
            {
                var single = new IssuePersonRequest
                {
                    DeviceSn = machine.MachineSN,
                    PersonType = request.PersonType,
                    PersonId = item.PersonId,
                    PersonName = item.PersonName,
                    Sex = item.Sex,
                    Door = item.Door,
                    Code = item.Code,
                    ClassId = item.ClassId,
                };

                var result = await _operations.IssuePersonAsync(
                    machine, prefix, PersonDataMapper.FromIssueRequest(single), cancellationToken);

                if (result.Success)
                {
                    succeeded++;
                }

                details.Add(ToItemResult(item.PersonId.ToString(), result.Success, result.Message, result.Code));
            }

            return BatchResult(machine, details, succeeded);
        }

        /// <summary>卡批量下发。</summary>
        private async Task<ExecutionResult> IssueCardBatchAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<CardBatchIssueRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            var details = new List<BatchItemResult>(request.Items.Count);
            var succeeded = 0;

            foreach (var item in request.Items)
            {
                string szUserId = $"{prefix}{item.PersonId}-{machine.MachineSN}";

                var result = await _operations.IssueCardAsync(machine, item.CardId, szUserId, cancellationToken);

                if (result.Success)
                {
                    succeeded++;
                }

                details.Add(ToItemResult(item.CardId, result.Success, result.Message, result.Code));
            }

            return BatchResult(machine, details, succeeded);
        }

        /// <summary>人脸批量下发（每条都要下载并压缩照片，耗时较长）。</summary>
        private async Task<ExecutionResult> IssueFaceBatchAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<FaceBatchIssueRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            var details = new List<BatchItemResult>(request.Items.Count);
            var succeeded = 0;

            foreach (var item in request.Items)
            {
                string szUserId = $"{prefix}{item.PersonId}-{machine.MachineSN}";

                var result = await _operations.IssueFaceAsync(machine, szUserId, item.PhotoUrl, cancellationToken);

                if (result.Success)
                {
                    succeeded++;
                }

                details.Add(ToItemResult(item.PersonId.ToString(), result.Success, result.Message, result.Code));
            }

            return BatchResult(machine, details, succeeded);
        }

        private static BatchItemResult ToItemResult(string key, bool success, string? message, DeviceOps.DeviceErrorCode code)
            => new()
            {
                Key = key,
                Success = success,
                Message = success ? null : message,
                ErrorCode = success ? null : code.ToString(),
            };

        private static ExecutionResult BatchResult(im_machine machine, List<BatchItemResult> details, int succeeded)
        {
            var data = new BatchTaskResultData
            {
                DeviceSn = machine.MachineSN,
                Total = details.Count,
                Succeeded = succeeded,
                Failed = details.Count - succeeded,
                Items = details,
            };

            if (data.Failed == 0)
            {
                return ExecutionResult.Ok($"批量下发完成：成功 {succeeded}/{details.Count} 条", data);
            }

            // 部分失败不整批重试：成功项已生效，重试会重复下发；由调用方按明细决定补发
            return ExecutionResult.Fail(
                $"批量下发部分失败：成功 {succeeded}/{details.Count} 条",
                data,
                retryable: false);
        }

        private async Task<ExecutionResult> InitDeviceAsync(
            im_machine machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var result = await _operations.InitAsync(machine, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("设备初始化成功", new TaskResultData { DeviceSn = machine.MachineSN })
                : ExecutionResult.Fail($"设备初始化失败：{result.Message}", retryable: result.Retryable);
        }

        #endregion
    }
}
