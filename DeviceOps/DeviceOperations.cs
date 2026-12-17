using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;
using NetSDKCS;
using System.Web;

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
            const string operation = "SetPersonInfo.Add";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId =>
                {
                    string szuserId = prefix + person.PersonId + "-" + machine.MachineSN;
                    var tempIdList = new List<returnErrorModel>();
                    try
                    {
                        var r = SetPersonInfo.Add(loginId, person, szuserId);
                        tempIdList.Add(new returnErrorModel
                        {
                            DataId = person.DataId,
                            Err = r.lb ? "新增人员信息成功" : r.erroStr,
                            ErrCode = 0
                        });
                        return (Ok: r.lb, Errors: tempIdList);
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"machineSn：{machine.MachineSN}；添加人员: {prefix + person.PersonId}", ex);
                        return (Ok: false, Errors: tempIdList);
                    }
                },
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
            const string operation = "SetPersonInfo.Del";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId =>
                {
                    var errors = new List<returnErrorModel>();
                    string szuserId = prefix + person.PersonId + "-" + machine.MachineSN;
                    try
                    {
                        var da = SetPersonInfo.Del(loginId, szuserId);
                        if (!da.lb)
                        {
                            errors.Add(new returnErrorModel
                            {
                                DataId = person.DataId,
                                Err = da.erroStr,
                                ErrCode = 0
                            });
                        }
                        return (Ok: da.lb, Errors: errors);
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"machineSn：{machine.MachineSN}；删除人员: {prefix + person.PersonId}", ex);
                        return (Ok: false, Errors: errors);
                    }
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
            const string operation = "SetPersonInfo.SetPermission";

            if (NotSupported(machine, DeviceCapabilities.Permission, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId =>
                {
                    string szuserId = prefix + permission.PersonId + "-" + machine.MachineSN;
                    try
                    {
                        // 姓名回填：未传 Name 时先读设备上现有姓名，避免 INSERT 覆盖丢姓名
                        if (string.IsNullOrWhiteSpace(permission.Name))
                        {
                            var existing = QueryAccessInfo.QueryPerson(loginId, szuserId, machine.MachineSN, prefix, permission.PersonId);
                            if (existing.Exists)
                            {
                                permission.Name = existing.Name;
                            }
                        }
                        var r = SetPersonInfo.SetPermission(loginId, permission, szuserId);
                        return (Ok: r.lb, Message: r.erroStr);
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"machineSn：{machine.MachineSN}；修改门权限: {prefix + permission.PersonId}", ex);
                        return (Ok: false, Message: ex.Message);
                    }
                },
                ct);

            return Map(machine, DeviceCapabilities.Permission, result, r => (r.Ok, r.Message), operation);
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
            const string operation = "AllInit";

            if (NotSupported(machine, DeviceCapabilities.Init, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                async loginId =>
                {
                    // 四件套：清卡 / 清人员 / 下发管理员 / 清人脸
                    bool ret1 = SetPersonCard.Clear(loginId);
                    bool ret2 = SetPersonInfo.Clear(loginId, 5000);
                    bool ret3 = SetPersonInfo.PostManager(loginId, machine.adminId, machine.adminName, machine.adminPwd);
                    bool ret4 = SetPersonFace.Clear(loginId);
                    if (!(ret1 && ret2 && ret3 && ret4))
                    {
                        return false;
                    }

                    // 门 1~15 时间段设置（1=家长, 2=职工, 其余=门N）
                    for (int i = 1; i < 16; i++)
                    {
                        string name = i switch { 1 => "家长", 2 => "职工", _ => "门" + i };
                        var doorData = new DoorData { groupID = i, fromTime1 = "00:00:00", toTime1 = "00:00:10", name = name };
                        var lb = SetDoor.SetTime(loginId, doorData);
                        LogHelper.Error("设置门" + i + "时间；是否成功" + lb);
                    }

                    // 全天候不通行模板（groupID=99）
                    var doorData1 = new DoorData { groupID = 99, fromTime1 = "00:00:00", toTime1 = "00:00:03", name = "全天候不通行模板" };
                    LogHelper.Error("设置门全天候不通行模板时间；是否成功" + SetDoor.SetTime(loginId, doorData1));

                    // 全天候通行模板（groupID=98）
                    var doorData2 = new DoorData { groupID = 98, fromTime1 = "00:00:00", toTime1 = "23:59:59", name = "全天候通行模板" };
                    LogHelper.Error("设置门全天候通行模板时间；是否成功" + SetDoor.SetTime(loginId, doorData2));

                    // 平台回执：初始化完成上报
                    string authorizationToken = PlatformApiClient.CreateToken(_settings.WebCheckCode1);
                    var url = Common.GetUrl(_settings.ReturnInitUrl, machine.MachineSN);
                    await PlatformApiClient.PutAsync(url, null, authorizationToken);

                    return true;
                },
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
            const string operation = "SyncPlatformPerson";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                async loginId =>
                {
                    var errors = new List<returnErrorModel>();
                    string szuserId = prefix + person.PersonId + "-" + machine.MachineSN;
                    bool ok;

                    switch (method)
                    {
                        case PersonMethod.Delete:
                        {
                            try
                            {
                                var da = SetPersonInfo.Del(loginId, szuserId);
                                ok = da.lb;
                                if (!ok)
                                {
                                    errors.Add(new returnErrorModel { DataId = person.DataId, Err = da.erroStr, ErrCode = 0 });
                                }
                            }
                            catch (Exception ex)
                            {
                                LogHelper.Error($"machineSn：{machine.MachineSN}；删除人员: {prefix + person.PersonId}", ex);
                                ok = false;
                            }
                            break;
                        }

                        case PersonMethod.Update:
                        {
                            // 人员基本信息
                            var personInfo = SetPersonInfo.Add(loginId, person, szuserId);
                            var ret1 = personInfo.lb;

                            // 删旧卡
                            if (!string.IsNullOrWhiteSpace(person.OldCardId))
                            {
                                SetPersonCard.Del(loginId, person.OldCardId);
                            }

                            // 添加新卡
                            if (!string.IsNullOrEmpty(person.CardId) && ret1)
                            {
                                var personCard = SetPersonCard.Add(loginId, person.CardId, szuserId);
                                ret1 = ret1 && personCard.lb;
                                if (!ret1)
                                {
                                    errors.Add(new returnErrorModel { DataId = person.DataId, Err = personCard.erroStr });
                                }
                            }

                            // 下发人脸
                            bool ret2 = false;
                            if (ret1 && person.PhotoUrl != "" && person.UpdatePhoto)
                            {
                                var per = await SetPersonFace.AddFaceAsync(loginId, szuserId, person.PhotoUrl);
                                ret2 = per.Success;
                                if (!ret2)
                                {
                                    errors.Add(new returnErrorModel { DataId = person.DataId, Err = per.ErrorMessage });
                                }
                            }

                            // 成功信息回填
                            if (ret2 || (ret1 && !person.UpdatePhoto))
                            {
                                errors.RemoveAll(w => w.DataId == person.DataId);
                                errors.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                            }

                            // 注意：UpdatePerson 即使人脸失败也返回 true
                            ok = true;
                            break;
                        }

                        default:
                        {
                            // Add 分支
                            var personInfo = SetPersonInfo.Add(loginId, person, szuserId);
                            var ret1 = personInfo.lb;

                            // 添加卡
                            if (!string.IsNullOrEmpty(person.CardId) && ret1)
                            {
                                var personCard = SetPersonCard.Add(loginId, person.CardId, szuserId);
                                ret1 = ret1 && personCard.lb;
                                if (!ret1)
                                {
                                    errors.Add(new returnErrorModel { DataId = person.DataId, Err = personCard.erroStr });
                                }
                            }

                            // 下发人脸
                            bool ret2 = false;
                            bool isSuccess = false;
                            if (ret1 && person.PhotoUrl != "" && person.UpdatePhoto)
                            {
                                var per = await SetPersonFace.AddFaceAsync(loginId, szuserId, person.PhotoUrl);
                                ret2 = per.Success;
                                isSuccess = ret2;
                                if (!isSuccess)
                                {
                                    errors.Add(new returnErrorModel { DataId = person.DataId, Err = per.ErrorMessage });
                                }
                            }

                            // 成功信息回填
                            if (isSuccess)
                            {
                                errors.RemoveAll(w => w.DataId == person.DataId);
                                errors.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                            }

                            ok = isSuccess;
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
            const string operation = "AuthPerson.Add";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                async loginId =>
                {
                    var detail = new OperationMachineResult();
                    try
                    {
                        // 人员类型映射："01"→"10", "02"→"20", "03"→"30"
                        string type = DevicePolicy.TryToDeviceUserPrefix(person.PersonType);
                        string szuserId = type + person.PersonId + "-" + machine.MachineSN;

                        var ret1 = false;
                        var personInfo = SetPersonInfo.Add(loginId, person, szuserId);
                        ret1 = personInfo.lb;
                        detail.IssuePersonInfoResult = new IssuePersonInfoResult
                        {
                            ErrorMessage = personInfo.erroStr,
                            Success = ret1
                        };
                        detail.Success = ret1;

                        // 添加卡
                        if (!string.IsNullOrEmpty(person.CardId) && ret1)
                        {
                            var personCard = SetPersonCard.Add(loginId, person.CardId, szuserId);
                            detail.Success = personCard.lb;
                            detail.IssuePersonCardResult = new IssuePersonCardResult
                            {
                                Success = personCard.lb,
                                ErrorMessage = personCard.erroStr
                            };
                        }

                        // 下发人脸
                        if (ret1 && !string.IsNullOrWhiteSpace(person.Pic))
                        {
                            var per = await SetPersonFace.AddFaceAsync(loginId, szuserId, person.Pic);
                            detail.IssuePersonFaceResult = new IssuePersonFaceResult
                            {
                                Success = per.Success,
                                ErrorMessage = per.ErrorMessage
                            };
                            detail.Success = per.Success;
                        }
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"MachineSN：{machine.MachineSN}，AuthPerson.Add：", ex);
                    }
                    return detail;
                },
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
            const string operation = "AuthPerson.Delete";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    // 人员类型映射："01"→"10", "02"→"20", "03"→"30"
                    string type = DevicePolicy.TryToDeviceUserPrefix(person.PersonType);
                    string szuserId = type + person.PersonId + "-" + machine.MachineSN;
                    try
                    {
                        var da = SetPersonInfo.Del(loginId, szuserId);
                        return (Ok: da.lb, Message: "");
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"MachineSN：{machine.MachineSN}，AuthPerson.Delete：", ex);
                        return (Ok: false, Message: "删除失败");
                    }
                },
                ct);

            return Map(machine, null, result, r => (r.Ok, r.Message), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SyncPlatformDoorAsync(
            im_machine machine, DoorData door, bool delete, CancellationToken ct = default)
        {
            string operation = delete ? "DeleteDoor" : "SetDoor";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    var failures = new List<ErrInfo>();
                    var successIds = new List<int>();

                    if (delete)
                    {
                        // 重置时间参数
                        door.fromTime1 = "00:00:00";
                        door.toTime1 = "00:01:00";
                        door.fromTime2 = string.Empty;
                        door.toTime2 = string.Empty;
                        door.fromTime3 = string.Empty;
                        door.toTime3 = string.Empty;
                        door.fromTime4 = string.Empty;
                        door.toTime4 = string.Empty;

                        if (!SetDoor.SetTime(loginId, door))
                        {
                            failures.Add(new ErrInfo { DataId = door.dataId, Err = "设置计划模板或者设置计划时间失败" });
                        }
                        else
                        {
                            successIds.Add(door.dataId);
                        }
                    }
                    else
                    {
                        // 构建门禁数据（注意：字段错配 fromTime3=toTime2/fromTime4=fromTime3 是既有报文格式，原样保留）
                        var doorData = new DoorData
                        {
                            groupID = door.groupID,
                            method = door.method,
                            TimePeriods = door.TimePeriods,
                            fromTime1 = door.fromTime1,
                            toTime1 = door.toTime1,
                            fromTime2 = door.fromTime2,
                            fromTime3 = door.toTime2,
                            fromTime4 = door.fromTime3,
                            toTime2 = door.toTime2,
                            toTime3 = door.toTime3,
                            toTime4 = door.toTime4,
                        };

                        if (!SetDoor.SetTime(loginId, doorData))
                        {
                            failures.Add(new ErrInfo { DataId = door.dataId, Err = "设置计划模板或者设置计划时间失败" });
                        }
                        else
                        {
                            successIds.Add(door.dataId);
                        }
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
            string operation = delete ? "AuthRule.DeleteDoor" : "AuthRule.SetDoor";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    var syncResults = new List<PutSyncDoorData>();
                    var currentTime = DateTime.Now;

                    if (delete)
                    {
                        // 删除门禁：重置为默认时段
                        var doorData = new DoorData
                        {
                            fromTime1 = "00:00:00",
                            toTime1 = "00:01:00",
                            fromTime2 = string.Empty,
                            toTime2 = string.Empty,
                            fromTime3 = string.Empty,
                            toTime3 = string.Empty,
                            fromTime4 = string.Empty,
                            toTime4 = string.Empty
                        };

                        if (SetDoor.SetTime(loginId, doorData))
                        {
                            syncResults.Add(CreateSyncResult(door.Id, 1, string.Empty, null, 3));
                        }
                        else
                        {
                            syncResults.Add(CreateSyncResult(door.Id, 1, "设置计划模板或者设置计划时间失败", currentTime, 2));
                        }
                    }
                    else
                    {
                        // 新增/更新门禁：下发周计划 + 假日组
                        var doorData = new DoorData
                        {
                            groupID = door.Code,
                            method = door.Method,
                            TimePeriods = door.TimePeriods,
                            HolidayGroupDatas = door.HolidayGroupDatas,
                            name = door.Name,
                        };

                        var ret = SetDoor.SetTime(loginId, doorData, out DoorIssueDetail timeDetail);
                        var holidayRet = SetDoor.SetHoliday(loginId, door.HolidayGroupDatas, door.Code,
                            out List<HolidayIssueDetail> holidayDetails);

                        var operationDoorResult = new OperationDoorResult
                        {
                            Success = ret && holidayRet,
                            IssueCardTemplateResult = ToIssueCardDoorResult(timeDetail),
                            IssueTimePeriodResult = ToIssueCardDoorResult(timeDetail, BuildTimePeriodResult(timeDetail.PlainContent)),
                        };

                        if (holidayDetails.Count > 0)
                        {
                            operationDoorResult.IssueCardHoliday = [];
                        }

                        foreach (var holidayDetail in holidayDetails)
                        {
                            var holidayGroupResult = new IssueCardHolidayGroup
                            {
                                HolidayGroupNo = holidayDetail.HolidayGroupNo,
                                Success = holidayDetail.Success,
                                RequestXML = holidayDetail.RequestContent,
                                ResponseXML = holidayDetail.ResponseContent,
                                ErrorMessage = holidayDetail.ErrorMessage,
                            };

                            if (holidayDetail.Plans.Count > 0)
                            {
                                holidayGroupResult.IssueCardHolidayPlanResult = [];
                            }

                            foreach (var planDetail in holidayDetail.Plans)
                            {
                                holidayGroupResult.IssueCardHolidayPlanResult!.Add(ToIssueCardDoorResult(planDetail));
                            }

                            operationDoorResult.IssueCardHoliday!.Add(holidayGroupResult);
                        }

                        var operationDoorResultStr = JsonHepler.ToJson(operationDoorResult);
                        syncResults.Add(new PutSyncDoorData
                        {
                            Id = door.Id,
                            State = operationDoorResult.Success ? 3 : 2,
                            ErrorMessage = operationDoorResult.Success ? string.Empty : BuildDoorErrorMsg(timeDetail, holidayDetails),
                            ErrorNumber = operationDoorResult.Success ? 1 : 0,
                            ErrorTime = operationDoorResult.Success ? null : currentTime,
                            OperationDoorResult = HttpUtility.UrlEncode(operationDoorResultStr),
                        });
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

        #region 查询 / 读取操作

        /// <inheritdoc />
        public async Task<DeviceResult<bool>> GetDoorConfigAsync(
            im_machine machine, CancellationToken ct = default)
        {
            const string operation = "SetDoor.GetConfig";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => SetDoor.GetConfig(loginId),
                ct);

            if (!result.Success)
            {
                return DeviceResult<bool>.Fail(result.Code, result.Message ?? "门禁配置读取失败", operation);
            }

            var ok = result.Data;
            return ok
                ? DeviceResult<bool>.Ok(true, "门禁配置读取成功")
                : DeviceResult<bool>.Fail(DeviceErrorCode.Unknown, "门禁配置读取失败", operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<WeekScheduleModel>> GetWeekScheduleAsync(
            im_machine machine, int index, CancellationToken ct = default)
        {
            const string operation = "SetSchedule.GetWeekSchedule";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    var ok = SetSchedule.GetWeekSchedule(loginId, index, machine.MachineSN, out var model, out var error);
                    return (Ok: ok, Model: model, Error: error);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult<WeekScheduleModel>.Fail(result.Code, result.Message ?? "周计划读取失败", operation);
            }

            var (ok, model, error) = result.Data;

            return ok
                ? DeviceResult<WeekScheduleModel>.Ok(model!, "周计划读取成功")
                : DeviceResult<WeekScheduleModel>.Fail(SdkErrorCatalog.Classify(error), error ?? "周计划读取失败", operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<HolidayConfigModel>> GetHolidayAsync(
            im_machine machine, int groupIndex, int planIndex, CancellationToken ct = default)
        {
            const string operation = "SetHoliday.GetHoliday";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    var ok = DaHuaMachineDocking.Distribute.SetHoliday.GetHoliday(
                        loginId, groupIndex, planIndex, machine.MachineSN, out var model, out var error);
                    return (Ok: ok, Model: model, Error: error);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult<HolidayConfigModel>.Fail(result.Code, result.Message ?? "假日读取失败", operation);
            }

            var (ok, model, error) = result.Data;

            return ok
                ? DeviceResult<HolidayConfigModel>.Ok(model!, "假日读取成功")
                : DeviceResult<HolidayConfigModel>.Fail(SdkErrorCatalog.Classify(error), error ?? "假日读取失败", operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<PersonInfoModel>> QueryPersonAsync(
            im_machine machine, string szUserId, string personType, int personId, CancellationToken ct = default)
        {
            const string operation = "QueryAccessInfo.QueryPerson";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => QueryAccessInfo.QueryPerson(loginId, szUserId, machine.MachineSN, personType, personId),
                ct);

            if (!result.Success)
            {
                return DeviceResult<PersonInfoModel>.Fail(result.Code, result.Message ?? "人员查询失败", operation);
            }

            var person = result.Data;

            return person != null
                ? DeviceResult<PersonInfoModel>.Ok(person, "人员查询成功")
                : DeviceResult<PersonInfoModel>.Ok(null!, "人员不存在");
        }

        /// <inheritdoc />
        public async Task<DeviceResult<PersonListResult>> QueryPersonPageAsync(
            im_machine machine, QueryPersonListRequest request, CancellationToken ct = default)
        {
            const string operation = "QueryAccessInfo.QueryPersonPage";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => QueryAccessInfo.QueryPersonPage(loginId, request),
                ct);

            if (!result.Success)
            {
                return DeviceResult<PersonListResult>.Fail(result.Code, result.Message ?? "人员列表查询失败", operation);
            }

            return DeviceResult<PersonListResult>.Ok(result.Data!, "人员列表查询成功");
        }

        /// <inheritdoc />
        public async Task<DeviceResult<CardInfoModel>> QueryCardAsync(
            im_machine machine, string platformCardNo, CancellationToken ct = default)
        {
            const string operation = "QueryAccessInfo.QueryCard";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => QueryAccessInfo.QueryCard(loginId, platformCardNo, machine.MachineSN),
                ct);

            if (!result.Success)
            {
                return DeviceResult<CardInfoModel>.Fail(result.Code, result.Message ?? "卡查询失败", operation);
            }

            var card = result.Data;

            return card != null
                ? DeviceResult<CardInfoModel>.Ok(card, "卡查询成功")
                : DeviceResult<CardInfoModel>.Ok(null!, "卡不存在");
        }

        /// <inheritdoc />
        public async Task<DeviceResult<List<CardInfoModel>>> QueryCardListAsync(
            im_machine machine, int take, CancellationToken ct = default)
        {
            const string operation = "QueryAccessInfo.QueryCardList";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => QueryAccessInfo.QueryCardList(loginId, machine.MachineSN, take),
                ct);

            if (!result.Success)
            {
                return DeviceResult<List<CardInfoModel>>.Fail(result.Code, result.Message ?? "卡列表查询失败", operation);
            }

            return DeviceResult<List<CardInfoModel>>.Ok(result.Data ?? new(), "卡列表查询成功");
        }

        /// <inheritdoc />
        public async Task<DeviceResult<FaceInfoModel>> QueryFaceAsync(
            im_machine machine, string szUserId, CancellationToken ct = default)
        {
            const string operation = "QueryAccessInfo.QueryFace";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => QueryAccessInfo.QueryFace(loginId, szUserId, machine.MachineSN),
                ct);

            if (!result.Success)
            {
                return DeviceResult<FaceInfoModel>.Fail(result.Code, result.Message ?? "人脸查询失败", operation);
            }

            var face = result.Data;

            return face != null
                ? DeviceResult<FaceInfoModel>.Ok(face, "人脸查询成功")
                : DeviceResult<FaceInfoModel>.Ok(null!, "人脸不存在");
        }

        /// <inheritdoc />
        public async Task<DeviceResult<FacePhotoModel>> QueryFacePhotoAsync(
            im_machine machine, string szUserId, string personType, int personId, CancellationToken ct = default)
        {
            const string operation = "QueryAccessInfo.QueryFacePhoto";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DownloadTimeoutMs,
                loginId => QueryAccessInfo.QueryFacePhoto(loginId, szUserId, machine.MachineSN, personType, personId),
                ct);

            if (!result.Success)
            {
                return DeviceResult<FacePhotoModel>.Fail(result.Code, result.Message ?? "人脸照片下载失败", operation);
            }

            return DeviceResult<FacePhotoModel>.Ok(result.Data!, "人脸照片下载成功");
        }

        /// <inheritdoc />
        public async Task<DeviceResult<List<Events>>> QueryDoorRecordsAsync(
            im_machine machine, DateTime startTime, DateTime endTime, CancellationToken ct = default)
        {
            const string operation = "QueryDoorRecord.Query";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => QueryDoorRecord.Query(
                    loginId, machine.MachineSN, startTime, endTime,
                    _settings.PicturePath, _settings.PictureUrl),
                ct);

            if (!result.Success)
            {
                return DeviceResult<List<Events>>.Fail(result.Code, result.Message ?? "门禁记录查询失败", operation);
            }

            return DeviceResult<List<Events>>.Ok(result.Data ?? new(), "门禁记录查询成功");
        }

        /// <inheritdoc />
        public async Task<DeviceResult<List<DoorRecordItem>>> QueryDoorRecordsRawAsync(
            im_machine machine, DateTime startTime, DateTime endTime, CancellationToken ct = default)
        {
            const string operation = "QueryDoorRecord.QueryWithRaw";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => QueryDoorRecord.QueryWithRaw(
                    loginId, machine.MachineSN, startTime, endTime,
                    _settings.PicturePath, _settings.PictureUrl),
                ct);

            if (!result.Success)
            {
                return DeviceResult<List<DoorRecordItem>>.Fail(result.Code, result.Message ?? "门禁记录查询失败", operation);
            }

            return DeviceResult<List<DoorRecordItem>>.Ok(result.Data ?? new(), "门禁记录查询成功");
        }

        /// <inheritdoc />
        public async Task<DeviceResult<List<AlarmRecordInfo>>> QueryAlarmRecordsAsync(
            im_machine machine, DateTime startTime, DateTime endTime, CancellationToken ct = default)
        {
            const string operation = "QueryDeviceRecord.QueryAlarmRecords";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId => QueryDeviceRecord.QueryAlarmRecords(loginId, machine.MachineSN, startTime, endTime),
                ct);

            if (!result.Success)
            {
                return DeviceResult<List<AlarmRecordInfo>>.Fail(result.Code, result.Message ?? "报警记录查询失败", operation);
            }

            return DeviceResult<List<AlarmRecordInfo>>.Ok(result.Data ?? new(), "报警记录查询成功");
        }

        /// <inheritdoc />
        public async Task<DeviceResult> ProbeAsync(im_machine machine, CancellationToken ct = default)
        {
            const string operation = "NETClient.QueryDeviceTime(Probe)";

            // 探活走 ExecuteProbeAsync：不受会话降级短路影响，也不改变会话健康状态（由看门狗按结果处理）
            var result = await _sessions.Get(machine.MachineSN).ExecuteProbeAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    NET_TIME deviceClock = default;
                    if (!NETClient.QueryDeviceTime(loginId, ref deviceClock, _options.DefaultTimeoutMs))
                    {
                        throw new InvalidOperationException(NETClient.GetLastError() ?? "QueryDeviceTime 失败");
                    }
                    return true;
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult.Fail(result.Code, result.Message ?? "设备探活失败", operation);
            }

            return DeviceResult.Ok("设备探活成功");
        }

        #endregion

        #region 带明细的门禁写操作（认证规则同步专用）

        /// <inheritdoc />
        public async Task<DeviceResult<DoorIssueDetail>> SetDoorTimeWithDetailAsync(
            im_machine machine, DoorData data, CancellationToken ct = default)
        {
            const string operation = "SetDoor.SetTime(WithDetail)";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    var ok = SetDoor.SetTime(loginId, data, out var detail);
                    return (Ok: ok, Detail: detail);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult<DoorIssueDetail>.Fail(result.Code, result.Message ?? "门禁时段设置失败", operation);
            }

            var (ok, detail) = result.Data;

            return ok
                ? DeviceResult<DoorIssueDetail>.Ok(detail, "门禁时段设置成功")
                : DeviceResult<DoorIssueDetail>.Fail(
                    SdkErrorCatalog.Classify(detail?.ErrorMessage),
                    detail?.ErrorMessage ?? "门禁时段设置失败",
                    operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<List<HolidayIssueDetail>>> SetDoorHolidayWithDetailAsync(
            im_machine machine, List<HolidayGroupData> groups, int doorNo, CancellationToken ct = default)
        {
            const string operation = "SetDoor.SetHoliday(WithDetail)";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
                {
                    var ok = SetDoor.SetHoliday(loginId, groups, doorNo, out var details);
                    return (Ok: ok, Details: details);
                },
                ct);

            if (!result.Success)
            {
                return DeviceResult<List<HolidayIssueDetail>>.Fail(result.Code, result.Message ?? "假日下发失败", operation);
            }

            var (ok, details) = result.Data;

            return ok
                ? DeviceResult<List<HolidayIssueDetail>>.Ok(details ?? new(), "假日下发成功")
                : DeviceResult<List<HolidayIssueDetail>>.Fail(
                    SdkErrorCatalog.Classify(details?.FirstOrDefault()?.ErrorMessage),
                    details?.FirstOrDefault()?.ErrorMessage ?? "假日下发失败",
                    operation);
        }

        #endregion

        #region 认证规则门禁辅助方法（从 SyncAuthRuleInformation 迁入）

        /// <summary>构造门禁同步回执结果</summary>
        private static PutSyncDoorData CreateSyncResult(Guid id, int errorNumber, string errorMsg, DateTime? errorTime, int state)
        {
            return new PutSyncDoorData
            {
                Id = id,
                ErrorMessage = errorMsg,
                ErrorNumber = errorNumber,
                ErrorTime = errorTime,
                State = state
            };
        }

        /// <summary>下发明细转换为门禁下发结果</summary>
        private static IssueCardDoorResult ToIssueCardDoorResult(DoorIssueDetail detail, string? content = null)
        {
            return new IssueCardDoorResult
            {
                Success = detail.Success,
                RequestXML = string.IsNullOrEmpty(content) ? detail.RequestContent : content,
                ResponseXML = detail.ResponseContent,
                ErrorMessage = detail.ErrorMessage,
            };
        }

        /// <summary>构建周计划时间点结果（只列启用的时段）</summary>
        private static string BuildTimePeriodResult(string timePeriodContent)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(timePeriodContent))
                {
                    return string.Empty;
                }

                var request = JsonHepler.FromJson<TimePeriodIssueRequest>(timePeriodContent);
                if (request?.TimePeriods == null || request.TimePeriods.Count == 0)
                {
                    return timePeriodContent;
                }

                return JsonHepler.ToJson(new
                {
                    request.CfgCmd,
                    request.GroupID,
                    timePeriods = request.TimePeriods
                        .Where(w => w.Enable)
                        .Select(w => new
                        {
                            w.Week,
                            w.WeekName,
                            w.Index,
                            w.Begin,
                            w.End
                        })
                });
            }
            catch (Exception ex)
            {
                LogHelper.Error($"构建周计划时间点结果异常（模板 {timePeriodContent}）：", ex);
                return timePeriodContent;
            }
        }

        /// <summary>汇总周计划与假日计划的下发失败原因</summary>
        private static string BuildDoorErrorMsg(DoorIssueDetail timeDetail, List<HolidayIssueDetail> holidayDetails)
        {
            var messages = new List<string>();

            if (!timeDetail.Success)
            {
                messages.Add($"周计划下发失败：{timeDetail.ErrorMessage}");
            }

            foreach (var holidayDetail in holidayDetails)
            {
                if (!holidayDetail.Success)
                {
                    messages.Add($"假日组 {holidayDetail.HolidayGroupNo} 下发失败：{holidayDetail.ErrorMessage}");
                }

                foreach (var planDetail in holidayDetail.Plans)
                {
                    if (!planDetail.Success)
                    {
                        messages.Add($"假日计划 {planDetail.HolidayPlanNo} 下发失败：{planDetail.ErrorMessage}");
                    }
                }
            }

            return string.Join("；", messages);
        }

        /// <summary>周计划时间点下发内容的反序列化模型</summary>
        private class TimePeriodIssueRequest
        {
            public string CfgCmd { get; set; } = string.Empty;
            public int GroupID { get; set; }
            public List<TimePeriodIssueItem>? TimePeriods { get; set; }
        }

        /// <summary>单个周计划时间点</summary>
        private class TimePeriodIssueItem
        {
            public int Week { get; set; }
            public string WeekName { get; set; } = string.Empty;
            public int Index { get; set; }
            public bool Enable { get; set; }
            public string Begin { get; set; } = string.Empty;
            public string End { get; set; } = string.Empty;
        }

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
