using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Services.Platform;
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
        private readonly PlatformCommandApplier _applier;
        private readonly ILogger<DeviceTaskExecutor> _logger;

        public DeviceTaskExecutor(
            DeviceManager devices,
            IDeviceOperations operations,
            PlatformCommandApplier applier,
            ILogger<DeviceTaskExecutor> logger)
        {
            _devices = devices;
            _operations = operations;
            _applier = applier;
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
                    DeviceTaskType.PlatformPersonSync => PlatformSyncTaskAsync(machine, task, cancellationToken),
                    DeviceTaskType.PlatformAuthPersonSync => PlatformSyncTaskAsync(machine, task, cancellationToken),
                    DeviceTaskType.PlatformDoorSync => PlatformSyncTaskAsync(machine, task, cancellationToken),
                    DeviceTaskType.PlatformLeaveSync => PlatformSyncTaskAsync(machine, task, cancellationToken),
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

        /// <summary>平台同步任务：统一载荷按平台无关命令执行（兼容旧任务载荷）</summary>
        private async Task<ExecutionResult> PlatformSyncTaskAsync(
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var modern = TryDeserialize<PlatformSyncTaskPayload>(task.PayloadJson);
            // 旧任务载荷没有 ProviderId：不能仅凭反序列化成功就当作新载荷（旧载荷的 person/door 字段会被误解析）
            if (modern != null
                && !string.IsNullOrWhiteSpace(modern.ProviderId)
                && (modern.Person != null || modern.Door != null || modern.Leave != null))
            {
                if (modern.Person != null)
                {
                    return await HandlePersonSyncAsync(machine, modern.Person, cancellationToken);
                }
                if (modern.Door != null)
                {
                    return await HandleDoorSyncAsync(machine, modern.Door, cancellationToken);
                }
                return await HandleLeaveSyncAsync(machine, modern.Leave!, cancellationToken);
            }

            return task.TaskType switch
            {
                DeviceTaskType.PlatformPersonSync => await HandleLegacyNormalPersonAsync(machine, task, cancellationToken),
                DeviceTaskType.PlatformAuthPersonSync => await HandleLegacyAuthPersonAsync(machine, task, cancellationToken),
                DeviceTaskType.PlatformDoorSync => await HandleLegacyDoorAsync(machine, task, cancellationToken),
                DeviceTaskType.PlatformLeaveSync => await HandleLegacyLeaveAsync(machine, task, cancellationToken),
                _ => ExecutionResult.Fail("不支持的任务类型"),
            };
        }

        private T? TryDeserialize<T>(string? json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<T>(json, JsonOptions);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private async Task<ExecutionResult> HandlePersonSyncAsync(
            DeviceConnection machine, PersonSyncCommand command, CancellationToken ct)
        {
            var result = await _applier.ApplyPersonAsync(machine, command, ct);
            bool ok = result.Success;

            if (command.AuthRuleProfile)
            {
                if (command.Operation == PersonSyncOperation.Delete)
                {
                    return ok
                        ? ExecutionResult.Ok("人员删除成功")
                        : ExecutionResult.Fail("人员删除失败", retryable: result.Retryable);
                }

                var detail = new PersonSyncDetail
                {
                    Success = ok,
                    InfoResult = result.InfoResult,
                    CardResult = result.CardResult,
                    FaceResult = result.FaceResult,
                };

                return ok
                    ? ExecutionResult.Ok("人员同步成功", detail)
                    : ExecutionResult.Fail("人员同步失败", detail, retryable: result.Retryable);
            }

            string describe = command.Operation switch
            {
                PersonSyncOperation.Delete => "删除",
                PersonSyncOperation.Update => "修改",
                _ => "新增",
            };

            if (ok)
            {
                return ExecutionResult.Ok($"{describe}人员成功");
            }

            // 恢复原实现：失败文案固定为"人员同步失败"（明细通过结果对象落库，不进 ErrorMessage）
            return ExecutionResult.Fail("人员同步失败", retryable: result.Retryable);
        }

        private async Task<ExecutionResult> HandleDoorSyncAsync(
            DeviceConnection machine, DoorSyncCommand command, CancellationToken ct)
        {
            var result = await _applier.ApplyDoorAsync(machine, command, ct);
            if (result.Success)
            {
                return ExecutionResult.Ok(command.Operation == 3 ? "门禁删除成功" : "门禁设置成功");
            }

            // 恢复原实现：门禁失败文案固定
            return ExecutionResult.Fail("门禁同步失败", retryable: result.Retryable);
        }

        private async Task<ExecutionResult> HandleLeaveSyncAsync(
            DeviceConnection machine, LeaveSyncCommand command, CancellationToken ct)
        {
            var result = await _applier.ApplyLeaveAsync(machine, command, ct);
            string defaultMessage = command.Reset ? "请假恢复成功" : "请假下发成功";
            // 恢复原实现：请假失败文案固定
            return result.Success
                ? ExecutionResult.Ok(result.ErrorMessage ?? defaultMessage)
                : ExecutionResult.Fail("请假下发失败", retryable: result.Retryable);
        }

        private async Task<ExecutionResult> HandleLegacyNormalPersonAsync(
            DeviceConnection machine, DeviceTask task, CancellationToken ct)
        {
            var payload = Deserialize<PlatformPersonPayload>(task);
            if (payload.Person == null)
            {
                return ExecutionResult.Fail("人员同步任务缺少人员数据", retryable: false);
            }

            var p = payload.Person;
            string personType = payload.Prefix switch
            {
                "10" => "01",
                "20" => "02",
                "30" => "03",
                _ => string.Empty,
            };

            var command = new PersonSyncCommand
            {
                Operation = payload.Method switch
                {
                    PersonMethod.Add => PersonSyncOperation.Add,
                    PersonMethod.Update => PersonSyncOperation.Update,
                    PersonMethod.Delete => PersonSyncOperation.Delete,
                    _ => PersonSyncOperation.Unknown,
                },
                RawMethod = (int)payload.Method,
                AuthRuleProfile = false,
                PlatformKey = p.DataId.ToString(),
                PersonType = personType,
                PersonId = p.PersonId,
                Name = p.Name,
                Sex = p.Sex,
                ClassId = p.ClassId,
                Code = p.Code,
                ChildName = p.ChildName,
                Relationship = p.Relationship,
                Door = p.Door,
                HolidayGroupCode = p.HolidayGroupCode,
                CardId = p.CardId,
                OldCardId = p.OldCardId,
                PhotoUrl = p.PhotoUrl,
                UpdatePhoto = p.UpdatePhoto,
            };

            return await HandlePersonSyncAsync(machine, command, ct);
        }

        private async Task<ExecutionResult> HandleLegacyAuthPersonAsync(
            DeviceConnection machine, DeviceTask task, CancellationToken ct)
        {
            var payload = Deserialize<PlatformAuthPersonPayload>(task);
            if (payload.Person == null)
            {
                return ExecutionResult.Fail("人员同步任务缺少人员数据", retryable: false);
            }

            var p = payload.Person;
            int method = p.Method ?? 0;
            var command = new PersonSyncCommand
            {
                Operation = method switch
                {
                    1 => PersonSyncOperation.Add,
                    2 => PersonSyncOperation.Update,
                    3 => PersonSyncOperation.Delete,
                    _ => PersonSyncOperation.Unknown,
                },
                RawMethod = method,
                AuthRuleProfile = true,
                PlatformKey = p.Id.ToString(),
                PersonType = p.PersonType ?? string.Empty,
                PersonId = p.PersonId ?? 0,
                Name = p.PersonName ?? string.Empty,
                DoorCode = p.DoorCode,
                HolidayGroupCode = p.HolidayGroupCode,
                HolidayPeriodCode = p.HolidayPeriodCode,
                CardId = p.CardId,
                PhotoUrl = p.Pic,
                UpdatePhoto = p.IsUpdatePic,
                SourceIdList = p.SourceId_List,
                SourceIdList1 = p.SourceId_List1,
            };

            return await HandlePersonSyncAsync(machine, command, ct);
        }

        private async Task<ExecutionResult> HandleLegacyDoorAsync(
            DeviceConnection machine, DeviceTask task, CancellationToken ct)
        {
            var payload = Deserialize<PlatformDoorPayload>(task);

            if (payload.AuthRule)
            {
                var d = payload.AuthRuleDoor;
                if (d == null)
                {
                    return ExecutionResult.Fail("门禁同步任务缺少门禁数据", retryable: false);
                }

                var authCommand = new DoorSyncCommand
                {
                    AuthRuleProfile = true,
                    Operation = d.Method,
                    PlatformKey = d.Id.ToString(),
                    GroupCode = d.Code,
                    Name = d.Name ?? string.Empty,
                    TimePeriods = d.TimePeriods ?? [],
                    HolidayGroupDatas = d.HolidayGroupDatas ?? [],
                };

                return await HandleDoorSyncAsync(machine, authCommand, ct);
            }

            var door = payload.Door;
            if (door == null)
            {
                return ExecutionResult.Fail("门禁同步任务缺少门禁数据", retryable: false);
            }

            var command = new DoorSyncCommand
            {
                AuthRuleProfile = false,
                Operation = door.method,
                PlatformKey = door.dataId.ToString(),
                GroupCode = door.groupID,
                Name = door.name ?? string.Empty,
                TimePeriods = door.TimePeriods ?? [],
                HolidayGroupDatas = [],
                FromTime1 = door.fromTime1 ?? string.Empty,
                ToTime1 = door.toTime1 ?? string.Empty,
                FromTime2 = door.fromTime2 ?? string.Empty,
                ToTime2 = door.toTime2 ?? string.Empty,
                FromTime3 = door.fromTime3 ?? string.Empty,
                ToTime3 = door.toTime3 ?? string.Empty,
                FromTime4 = door.fromTime4 ?? string.Empty,
                ToTime4 = door.toTime4 ?? string.Empty,
            };

            return await HandleDoorSyncAsync(machine, command, ct);
        }

        private async Task<ExecutionResult> HandleLegacyLeaveAsync(
            DeviceConnection machine, DeviceTask task, CancellationToken ct)
        {
            var payload = Deserialize<PlatformLeavePayload>(task);
            if (payload.Person == null || string.IsNullOrWhiteSpace(payload.UserId))
            {
                return ExecutionResult.Fail("请假同步任务缺少人员数据", retryable: false);
            }

            var p = payload.Person;
            var command = new LeaveSyncCommand
            {
                AuthRuleProfile = payload.AuthRule,
                Reset = payload.Reset,
                PlatformKey = string.Empty,
                PersonType = p.PersonType ?? string.Empty,
                PersonId = p.PersonId,
                PersonName = p.PersonName ?? string.Empty,
                BeginTime = p.BeginTime ?? string.Empty,
                EndTime = p.EndTime ?? string.Empty,
                PlanTemplateNo = p.PlanTemplateNo ?? string.Empty,
                ValidEnable = p.ValidEnable,
                HolidayGroupCode = p.HolidayGroupCode ?? [],
            };

            return await HandleLeaveSyncAsync(machine, command, ct);
        }

        #endregion

        /// <summary>
        /// 修改人员门权限（门序号 / 开门时段 / 假日计划 / 首卡权限）
        /// </summary>
        private async Task<ExecutionResult> SetPersonPermissionAsync(
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<SetPersonPermissionRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var permission = new PersonPermission
            {
                DeviceUserId = szUserId,
                UserType = prefix,
                PersonId = request.PersonId,
                Name = request.PersonName,
                Doors = request.Doors ?? new List<int>(),
                TimeSections = request.TimeSections ?? new List<int>(),
                SpecialDays = request.SpecialDays ?? new List<int>(),
                FirstEnterDoors = request.FirstEnterDoors ?? new List<int>(),
                ValidBeginTime = request.ValidBeginTime,
                ValidEndTime = request.ValidEndTime,
            };

            var result = await _operations.SetPersonPermissionAsync(machine, szUserId, permission, cancellationToken);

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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<IssuePersonRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            // 仅下发人员基本信息：卡走 /api/access-control/cards/issue，人脸走 /api/access-control/faces/issue
            var person = PersonDataMapper.FromIssueRequest(request);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var result = await _operations.IssuePersonAsync(machine, szUserId, person, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("人员下发成功", new TaskResultData
                {
                    DeviceSn = machine.MachineSN,
                    PersonId = request.PersonId,
                    UserId = szUserId,
                    Errors = result.Data
                })
                : ExecutionResult.Fail($"人员下发失败：{result.Message}", result.Data, result.Retryable);
        }

        private async Task<ExecutionResult> DeletePersonAsync(
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var request = Deserialize<DeletePersonRequest>(task);
            string prefix = PersonTypes.ToDevicePrefix(request.PersonType);

            var person = PersonDataMapper.FromDeleteRequest(request);
            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";

            var result = await _operations.DeletePersonAsync(machine, szUserId, person, cancellationToken);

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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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

                string szUserId = $"{prefix}{item.PersonId}-{machine.MachineSN}";
                var result = await _operations.IssuePersonAsync(
                    machine, szUserId, PersonDataMapper.FromIssueRequest(single), cancellationToken);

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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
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

        private static ExecutionResult BatchResult(DeviceConnection machine, List<BatchItemResult> details, int succeeded)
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
            DeviceConnection machine, DeviceTask task, CancellationToken cancellationToken)
        {
            var result = await _operations.InitAsync(machine, cancellationToken);

            return result.Success
                ? ExecutionResult.Ok("设备初始化成功", new TaskResultData { DeviceSn = machine.MachineSN })
                : ExecutionResult.Fail($"设备初始化失败：{result.Message}", retryable: result.Retryable);
        }

        #endregion
    }
}
