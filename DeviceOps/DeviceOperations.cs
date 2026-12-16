using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;
using NetSDKCS;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// <see cref="IDeviceOperations"/> 的默认实现：所有调用都经过
    /// <see cref="DeviceSession"/>（按设备串行、超时、错误分类、降级快速失败），
    /// 底层仍是既有 Distribute / Customize 方法（<b>设备报文与参数不变</b>）。
    ///
    /// <para>
    /// 能力标注：配置里标注为"不支持"的能力、或运行期返回"不支持"的能力，
    /// 之后直接快速失败，不再向设备发无效请求。
    /// </para>
    /// </summary>
    public sealed class DeviceOperations : IDeviceOperations
    {
        private readonly DeviceSessionRegistry _sessions;
        private readonly DeviceCapabilities _capabilities;
        private readonly DeviceOpsOptions _options;
        private readonly Settings _settings;

        public DeviceOperations(
            DeviceSessionRegistry sessions,
            DeviceCapabilities capabilities,
            DeviceOpsOptions options,
            Settings settings)
        {
            _sessions = sessions;
            _capabilities = capabilities;
            _options = options;
            _settings = settings;
        }

        /// <inheritdoc />
        public async Task<DeviceResult<List<returnErrorModel>>> IssuePersonAsync(
            im_machine machine, string prefix, PersonData person, CancellationToken ct = default)
        {
            const string operation = "SyncInformation.AddPersonInfo";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                _ => SyncInformation.AddPersonInfo(machine, prefix, person),
                ct);

            if (!result.Success)
            {
                return DeviceResult<List<returnErrorModel>>.Fail(result.Code, result.Message ?? "人员下发失败", operation);
            }

            var (ok, errors) = result.Data;

            return ok
                ? DeviceResult<List<returnErrorModel>>.Ok(errors, "人员下发成功")
                : DeviceResult<List<returnErrorModel>>.Fail(
                    SdkErrorCatalog.Classify(Describe(errors)),
                    Describe(errors) ?? "人员下发失败",
                    operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<List<returnErrorModel>>> DeletePersonAsync(
            im_machine machine, string prefix, PersonData person, CancellationToken ct = default)
        {
            const string operation = "SyncInformation.DeletePerson";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                _ =>
                {
                    var errors = new List<returnErrorModel>();
                    var ok = SyncInformation.DeletePerson(machine, prefix, person, ref errors);
                    return (Ok: ok, Errors: errors);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult<List<returnErrorModel>>.Fail(result.Code, result.Message ?? "人员删除失败", operation);
            }

            var (ok, errors) = result.Data;

            return ok
                ? DeviceResult<List<returnErrorModel>>.Ok(errors, "人员删除成功")
                : DeviceResult<List<returnErrorModel>>.Fail(
                    SdkErrorCatalog.Classify(Describe(errors)),
                    Describe(errors) ?? "人员删除失败",
                    operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SetPersonPermissionAsync(
            im_machine machine, string prefix, PersonPermission permission, CancellationToken ct = default)
        {
            const string operation = "SyncInformation.SetPersonPermission";

            if (NotSupported(machine, DeviceCapabilities.Permission, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                _ => SyncInformation.SetPersonPermission(machine, prefix, permission),
                ct);

            return Map(machine, DeviceCapabilities.Permission, result, r => (r.lb, r.erroStr), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> IssueCardAsync(
            im_machine machine, string cardId, string szUserId, CancellationToken ct = default)
        {
            const string operation = "SetPersonCard.Add";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => SetPersonCard.Add(loginId, cardId, szUserId),
                ct);

            return Map(machine, null, result, r => (r.lb, r.erroStr), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> DeleteCardAsync(
            im_machine machine, string cardId, CancellationToken ct = default)
        {
            const string operation = "SetPersonCard.Del";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => SetPersonCard.Del(loginId, cardId),
                ct);

            return Map(machine, null, result, r => (r.lb, r.erroStr), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> IssueFaceAsync(
            im_machine machine, string szUserId, string photoUrl, CancellationToken ct = default)
        {
            const string operation = "SetPersonFace.AddFaceAsync";

            if (NotSupported(machine, DeviceCapabilities.Face, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DownloadTimeoutMs,
                loginId => SetPersonFace.AddFaceAsync(loginId, szUserId, photoUrl),
                ct);

            return Map(machine, DeviceCapabilities.Face, result, r => (r.Success, r.ErrorMessage), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> DeleteFaceAsync(
            im_machine machine, string szUserId, CancellationToken ct = default)
        {
            const string operation = "SetPersonFace.DeleteFace";

            if (NotSupported(machine, DeviceCapabilities.Face, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => SetPersonFace.DeleteFace(loginId, szUserId),
                ct);

            return Map(machine, DeviceCapabilities.Face, result, r => (r.Success, r.ErrorMessage), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SetDoorTimeAsync(
            im_machine machine, DoorData data, CancellationToken ct = default)
        {
            const string operation = "SetDoor.SetTime";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => SetDoor.SetTime(loginId, data),
                ct);

            return Map(machine, null, result, ok => (ok, ok ? "门禁时段设置成功" : "门禁时段设置失败"), operation);
        }

        /// <inheritdoc />
        /// <inheritdoc />
        public async Task<DeviceResult> OpenDoorAsync(
            im_machine machine, int doorNo, CancellationToken ct = default)
        {
            const string operation = "DoorControl.Open";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => DoorControl.Open(loginId, doorNo),
                ct);

            return Map(machine, null, result, r => (r.Ok, r.Ok ? "开门成功" : r.Error), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> CloseDoorAsync(
            im_machine machine, int doorNo, CancellationToken ct = default)
        {
            const string operation = "DoorControl.Close";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => DoorControl.Close(loginId, doorNo),
                ct);

            return Map(machine, null, result, r => (r.Ok, r.Ok ? "关门成功" : r.Error), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SetDoorStateAsync(
            im_machine machine, int doorNo, DoorRunningState state, CancellationToken ct = default)
        {
            const string operation = "SetDoor.SetAccessState";

            var sdkState = state switch
            {
                DoorRunningState.AlwaysOpen => EM_CFG_ACCESS_STATE.OPENALWAYS,
                DoorRunningState.AlwaysClose => EM_CFG_ACCESS_STATE.CLOSEALWAYS,
                _ => EM_CFG_ACCESS_STATE.NORMAL,
            };

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => SetDoor.SetAccessState(loginId, doorNo, sdkState),
                ct);

            var label = state switch
            {
                DoorRunningState.AlwaysOpen => "常开",
                DoorRunningState.AlwaysClose => "常闭",
                _ => "正常",
            };

            return Map(machine, null, result, r => (r.Ok, r.Ok ? $"已设置为{label}" : r.Error), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<string>> GetDoorStatusAsync(
            im_machine machine, int doorNo, CancellationToken ct = default)
        {
            const string operation = "DoorControl.GetStatus";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => DoorControl.GetStatus(loginId, doorNo),
                ct);

            if (!result.Success)
            {
                return DeviceResult<string>.Fail(result.Code, result.Message ?? "门状态查询失败", operation);
            }

            var (ok, status, error) = result.Data;

            return ok
                ? DeviceResult<string>.Ok(status ?? "UNKNOWN", "门状态查询成功")
                : DeviceResult<string>.Fail(SdkErrorCatalog.Classify(error), error ?? "门状态查询失败", operation);
        }

        public async Task<DeviceResult> SetWeekScheduleAsync(
            im_machine machine, SetWeekScheduleRequest request, CancellationToken ct = default)
        {
            const string operation = "SetSchedule.SetWeekSchedule";

            if (NotSupported(machine, DeviceCapabilities.WeekPlan, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    var ok = SetSchedule.SetWeekSchedule(loginId, request, out var error);
                    return (Ok: ok, Error: error);
                },
                ct);

            return Map(machine, DeviceCapabilities.WeekPlan, result, r => (r.Ok, r.Ok ? "周计划设置成功" : r.Error), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SetHolidayAsync(
            im_machine machine, SetHolidayRequest request, CancellationToken ct = default)
        {
            const string operation = "SetHoliday.SetHolidayConfig";

            if (NotSupported(machine, DeviceCapabilities.HolidayPlan, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    var ok = DaHuaMachineDocking.Distribute.SetHoliday.SetHolidayConfig(loginId, request, out var error);
                    return (Ok: ok, Error: error);
                },
                ct);

            return Map(machine, DeviceCapabilities.HolidayPlan, result, r => (r.Ok, r.Ok ? "假日组与假日计划设置成功" : r.Error), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> InitAsync(im_machine machine, CancellationToken ct = default)
        {
            const string operation = "SyncInformation.AllInit";

            if (NotSupported(machine, DeviceCapabilities.Init, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                _ => SyncInformation.AllInit(machine, _settings),
                ct);

            return Map(machine, DeviceCapabilities.Init, result, ok => (ok, ok ? "设备初始化成功" : "设备初始化失败"), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<DateTime>> GetDeviceClockAsync(
            im_machine machine, CancellationToken ct = default)
        {
            const string operation = "NETClient.QueryDeviceTime";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    NET_TIME deviceClock = default;
                    var ok = NETClient.QueryDeviceTime(loginId, ref deviceClock, _options.DefaultTimeoutMs);
                    return (Ok: ok, Clock: ok ? deviceClock.ToDateTime() : default);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult<DateTime>.Fail(result.Code, result.Message ?? "设备时间读取失败", operation);
            }

            var (ok, clock) = result.Data;

            return ok
                ? DeviceResult<DateTime>.Ok(clock, $"设备时间 {clock:yyyy-MM-dd HH:mm:ss}")
                : DeviceResult<DateTime>.Fail(
                    SdkErrorCatalog.Classify(NETClient.GetLastError()),
                    NETClient.GetLastError() ?? "设备时间读取失败",
                    operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SetDeviceClockAsync(
            im_machine machine, DateTime deviceClock, CancellationToken ct = default)
        {
            const string operation = "NETClient.SetupDeviceTime";

            // 兜底：基准时间取值异常（默认值 / 解析失败）时绝不写设备，避免把设备时间改成 0001 年
            if (deviceClock == default || deviceClock.Year < 2000 || deviceClock.Year > 2100)
            {
                return DeviceResult.Fail(
                    DeviceErrorCode.InvalidArgument,
                    $"设备墙钟取值异常（{deviceClock:yyyy-MM-dd HH:mm:ss}），已拒绝下发",
                    operation);
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => NETClient.SetupDeviceTime(loginId, NET_TIME.FromDateTime(deviceClock)),
                ct);

            return Map(
                machine,
                null,
                result,
                ok => (ok, ok ? $"设备时间已校准为 {deviceClock:yyyy-MM-dd HH:mm:ss}" : "设备校时失败"),
                operation);
        }

        #region 队列模式（平台同步）

        /// <inheritdoc />
        public async Task<DeviceResult> SyncPlatformPersonAsync(
            im_machine machine, string prefix, PersonData person, PersonMethod method, CancellationToken ct = default)
        {
            const string operation = "SyncInformation.PlatformPerson";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                async _ =>
                {
                    var errors = new List<returnErrorModel>();
                    bool ok;

                    switch (method)
                    {
                        case PersonMethod.Delete:
                            ok = SyncInformation.DeletePerson(machine, prefix, person, ref errors);
                            break;

                        case PersonMethod.Update:
                        {
                            var (lb, list) = await SyncInformation.UpdatePerson(machine, prefix, person).ConfigureAwait(false);
                            ok = lb;
                            errors = list ?? errors;
                            break;
                        }

                        default:
                        {
                            var (lb, list) = await SyncInformation.AddPerson(machine, prefix, person).ConfigureAwait(false);
                            ok = lb;
                            errors = list ?? errors;
                            break;
                        }
                    }

                    return (Ok: ok, Errors: errors);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult.Fail(result.Code, result.Message ?? "人员同步失败", operation);
            }

            var (success, errorList) = result.Data;

            return success
                ? DeviceResult.Ok($"{Describe(method)}人员成功")
                : DeviceResult.Fail(
                    SdkErrorCatalog.Classify(Describe(errorList)),
                    Describe(errorList) ?? $"{Describe(method)}人员失败",
                    operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<OperationMachineResult>> SyncPlatformAuthPersonAsync(
            im_machine machine, SyncPersonDataPage person, CancellationToken ct = default)
        {
            const string operation = "SyncAuthRuleInformation.AddPerson";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                _ => SyncAuthRuleInformation.AddPersonAsync(machine, _settings, person),
                ct);

            if (!result.Success)
            {
                return DeviceResult<OperationMachineResult>.Fail(result.Code, result.Message ?? "人员同步失败", operation);
            }

            // 业务失败也带回明细：回执报文需要人员 / 卡 / 人脸三段结果
            var detail = result.Data;

            return DeviceResult<OperationMachineResult>.Ok(detail, detail.Success ? "人员同步成功" : "人员同步失败");
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SyncPlatformAuthPersonDeleteAsync(
            im_machine machine, SyncPersonDataPage person, CancellationToken ct = default)
        {
            const string operation = "SyncAuthRuleInformation.DeletePerson";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                _ => SyncAuthRuleInformation.DeletePerson(machine, person),
                ct);

            return Map(machine, null, result, r => (r.Item1, r.Item2), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SyncPlatformDoorAsync(
            im_machine machine, DoorData door, bool delete, CancellationToken ct = default)
        {
            string operation = delete ? "SyncInformation.DeleteDoor" : "SyncInformation.SetDoor";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                _ =>
                {
                    var successIds = new List<int>();
                    var failures = new List<ErrInfo>();

                    if (delete)
                    {
                        SyncInformation.HandleDeleteDoorData(machine, door, successIds, failures);
                    }
                    else
                    {
                        SyncInformation.HandleAddOrUpdateDoor(machine, door, DateTime.Now, successIds, failures);
                    }

                    return (Failures: failures, Error: failures.FirstOrDefault()?.Err);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult.Fail(result.Code, result.Message ?? "门禁同步失败", operation);
            }

            var (failures, error) = result.Data;

            return failures.Count == 0
                ? DeviceResult.Ok(delete ? "门禁删除成功" : "门禁设置成功")
                : DeviceResult.Fail(SdkErrorCatalog.Classify(error), error ?? "门禁设置失败", operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SyncPlatformAuthDoorAsync(
            im_machine machine, AuthRuleDoorData door, bool delete, CancellationToken ct = default)
        {
            string operation = delete ? "SyncAuthRuleInformation.DeleteDoor" : "SyncAuthRuleInformation.SetDoor";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                _ =>
                {
                    var syncResults = new List<PutSyncDoorData>();

                    if (delete)
                    {
                        SyncAuthRuleInformation.HandleDeleteDoor(machine, door, DateTime.Now, syncResults);
                    }
                    else
                    {
                        SyncAuthRuleInformation.HandleAddOrUpdateDoor(machine, door, DateTime.Now, syncResults);
                    }

                    return syncResults.FirstOrDefault(r => r.State == 2);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult.Fail(result.Code, result.Message ?? "门禁同步失败", operation);
            }

            var failed = result.Data;

            return failed == null
                ? DeviceResult.Ok(delete ? "门禁删除成功" : "门禁设置成功")
                : DeviceResult.Fail(
                    SdkErrorCatalog.Classify(failed.ErrorMessage),
                    failed.ErrorMessage ?? "门禁设置失败",
                    operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SyncPlatformLeaveAsync(
            im_machine machine, Person person, string userId, CancellationToken ct = default)
        {
            const string operation = "SetPersonInfo.Set";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => SetPersonInfo.Set(loginId, person, userId),
                ct);

            return Map(machine, null, result, r => (r.lb, r.erroStr), operation);
        }

        /// <summary>人员操作的中文说明（日志用）。</summary>
        private static string Describe(PersonMethod method) => method switch
        {
            PersonMethod.Delete => "删除",
            PersonMethod.Update => "修改",
            _ => "新增",
        };

        #endregion

        #region 结果映射与能力标注

        /// <summary>已知不支持时直接返回失败（不向设备发请求）。</summary>
        private DeviceResult? NotSupported(im_machine machine, string capability, string operation)
            => _capabilities.IsKnownUnsupported(machine.MachineSN, capability)
                ? DeviceResult.Fail(
                    DeviceErrorCode.NotSupported,
                    $"设备 {machine.MachineSN} 不支持该能力（{capability}），已跳过",
                    operation)
                : null;

        /// <summary>把 SDK 返回形态映射为统一结果（业务失败也归入错误分类）。</summary>
        private DeviceResult Map<T>(
            im_machine machine,
            string? capability,
            DeviceResult<T> result,
            Func<T, (bool Ok, string? Message)> evaluate,
            string operation)
        {
            DeviceResult final;

            if (!result.Success)
            {
                final = DeviceResult.Fail(result.Code, result.Message ?? "设备调用失败", operation);
            }
            else
            {
                var (ok, message) = evaluate(result.Data!);
                final = ok
                    ? DeviceResult.Ok(message)
                    : DeviceResult.Fail(SdkErrorCatalog.Classify(message), message ?? "设备操作失败", operation);
            }

            TrackCapability(machine, capability, final.Code);

            return final;
        }

        /// <summary>运行期学习：设备返回"不支持"时记入能力标注。</summary>
        private void TrackCapability(im_machine machine, string? capability, DeviceErrorCode code)
        {
            if (!string.IsNullOrWhiteSpace(capability) && code == DeviceErrorCode.NotSupported)
            {
                _capabilities.MarkUnsupported(machine.MachineSN, capability!);
                LogHelper.Info($"设备 {machine.MachineSN} 标注为不支持能力：{capability}");
            }
        }

        private static string? Describe(List<returnErrorModel>? errors)
        {
            if (errors == null || errors.Count == 0)
            {
                return null;
            }

            var first = errors[0];
            var detail = first?.ToString();

            return string.IsNullOrWhiteSpace(detail)
                ? $"设备返回 {errors.Count} 项错误"
                : $"{detail}（共 {errors.Count} 项）";
        }

        #endregion
    }
}
