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
            DeviceConnection machine, string szUserId, PersonData person, CancellationToken ct = default)
        {
            const string operation = "SetPersonInfo.Add";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId =>
                {
                    var tempIdList = new List<returnErrorModel>();
                    try
                    {
                        var r = SetPersonInfo.Add(loginId, person, szUserId);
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
                        LogHelper.Error($"machineSn：{machine.MachineSN}；添加人员: {szUserId}", ex);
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
            DeviceConnection machine, string szUserId, PersonData person, CancellationToken ct = default)
        {
            const string operation = "SetPersonInfo.Del";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId =>
                {
                    var errors = new List<returnErrorModel>();
                    try
                    {
                        var da = SetPersonInfo.Del(loginId, szUserId);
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
                        LogHelper.Error($"machineSn：{machine.MachineSN}；删除人员: {szUserId}", ex);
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
            DeviceConnection machine, string szUserId, PersonPermission permission, CancellationToken ct = default)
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
                    try
                    {
                        // 姓名回填：未传 Name 时先读设备上现有姓名，避免 INSERT 覆盖丢姓名
                        if (string.IsNullOrWhiteSpace(permission.Name))
                        {
                            var existing = QueryAccessInfo.QueryPerson(
                                loginId, szUserId, machine.MachineSN, permission.UserType, permission.PersonId);
                            if (existing.Exists)
                            {
                                permission.Name = existing.Name;
                            }
                        }
                        var r = SetPersonInfo.SetPermission(loginId, permission, szUserId);
                        return (Ok: r.lb, Message: r.erroStr);
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"machineSn：{machine.MachineSN}；修改门权限: {szUserId}", ex);
                        return (Ok: false, Message: ex.Message);
                    }
                },
                ct);

            return Map(machine, DeviceCapabilities.Permission, result, r => (r.Ok, r.Message), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult> IssueCardAsync(
            DeviceConnection machine, string cardId, string szUserId, CancellationToken ct = default)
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
            DeviceConnection machine, string cardId, CancellationToken ct = default)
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
            DeviceConnection machine, string szUserId, string photoUrl, CancellationToken ct = default)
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
            DeviceConnection machine, string szUserId, CancellationToken ct = default)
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
            DeviceConnection machine, DoorData data, CancellationToken ct = default)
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
            DeviceConnection machine, int doorNo, CancellationToken ct = default)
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
            DeviceConnection machine, int doorNo, CancellationToken ct = default)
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
            DeviceConnection machine, int doorNo, DoorRunningState state, CancellationToken ct = default)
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
            DeviceConnection machine, int doorNo, CancellationToken ct = default)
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
            DeviceConnection machine, SetWeekScheduleRequest request, CancellationToken ct = default)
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
            DeviceConnection machine, SetHolidayRequest request, CancellationToken ct = default)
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
        public async Task<DeviceResult> InitAsync(DeviceConnection machine, CancellationToken ct = default)
        {
            const string operation = "AllInit";

            if (NotSupported(machine, DeviceCapabilities.Init, operation) is { } skip)
            {
                return skip;
            }

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                loginId =>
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

                    // 平台初始化完成回执由编排器调 IPlatformIntegration.ReportInitAsync 上报
                    return true;
                },
                ct);

            return Map(machine, DeviceCapabilities.Init, result, ok => (ok, ok ? "设备初始化成功" : "设备初始化失败"), operation);
        }

        /// <inheritdoc />
        public async Task<DeviceResult<DateTime>> GetDeviceClockAsync(
            DeviceConnection machine, CancellationToken ct = default)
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
            DeviceConnection machine, DateTime deviceClock, CancellationToken ct = default)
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


        /// <inheritdoc />
        public async Task<DeviceResult<DevicePersonApplyDetail>> ApplyPersonAsync(
            DeviceConnection machine, DevicePersonApplyInput input, CancellationToken ct = default)
        {
            const string operation = "AuthPerson.Add";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.QueryTimeoutMs,
                async loginId =>
                {
                    var detail = new DevicePersonApplyDetail();
                    try
                    {
                        var ret1 = false;
                        var personInfo = SetPersonInfo.AddByDoorCodes(
                            loginId, input.Name, input.DoorCode ?? string.Empty, input.HolidayPeriodCode, input.DeviceUserId);
                        ret1 = personInfo.lb;
                        detail.InfoResult = new DevicePersonDetailResult
                        {
                            ErrorMessage = personInfo.erroStr,
                            Success = ret1,
                        };
                        detail.Success = ret1;

                        if (!string.IsNullOrEmpty(input.CardId) && ret1)
                        {
                            var personCard = SetPersonCard.Add(loginId, input.CardId, input.DeviceUserId);
                            detail.Success = personCard.lb;
                            detail.CardResult = new DevicePersonDetailResult
                            {
                                Success = personCard.lb,
                                ErrorMessage = personCard.erroStr,
                            };
                        }

                        if (ret1 && !string.IsNullOrWhiteSpace(input.PhotoUrl))
                        {
                            var per = await SetPersonFace.AddFaceAsync(loginId, input.DeviceUserId, input.PhotoUrl);
                            detail.FaceResult = new DevicePersonDetailResult
                            {
                                Success = per.Success,
                                ErrorMessage = per.ErrorMessage,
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
                return DeviceResult<DevicePersonApplyDetail>.Fail(result.Code, result.Message ?? "人员同步失败", operation);
            }

            var detail = result.Data;
            return DeviceResult<DevicePersonApplyDetail>.Ok(detail, detail.Success ? "人员同步成功" : "人员同步失败");
        }

        /// <inheritdoc />
        public async Task<DeviceResult> SetPersonValidityAsync(
            DeviceConnection machine, Person person, string userId, CancellationToken ct = default)
        {
            const string operation = "SetPersonInfo.Set";

            var result = await _sessions.Get(machine.MachineSN).ExecuteAsync(
                operation,
                _options.DefaultTimeoutMs,
                loginId => SetPersonInfo.Set(loginId, person, userId),
                ct);

            return Map(machine, null, result, r => (r.lb, r.erroStr), operation);
        }

        #region 查询 / 读取操作

        /// <inheritdoc />
        public async Task<DeviceResult<bool>> GetDoorConfigAsync(
            DeviceConnection machine, CancellationToken ct = default)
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
            DeviceConnection machine, int index, CancellationToken ct = default)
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
            DeviceConnection machine, int groupIndex, int planIndex, CancellationToken ct = default)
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
            DeviceConnection machine, string szUserId, string personType, int personId, CancellationToken ct = default)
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
            DeviceConnection machine, QueryPersonListRequest request, CancellationToken ct = default)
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
            DeviceConnection machine, string platformCardNo, CancellationToken ct = default)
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
            DeviceConnection machine, int take, CancellationToken ct = default)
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
            DeviceConnection machine, string szUserId, CancellationToken ct = default)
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
            DeviceConnection machine, string szUserId, string personType, int personId, CancellationToken ct = default)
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
            DeviceConnection machine, DateTime startTime, DateTime endTime, CancellationToken ct = default)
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
            DeviceConnection machine, DateTime startTime, DateTime endTime, CancellationToken ct = default)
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
            DeviceConnection machine, DateTime startTime, DateTime endTime, CancellationToken ct = default)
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
        public async Task<DeviceResult> ProbeAsync(DeviceConnection machine, CancellationToken ct = default)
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
            DeviceConnection machine, DoorData data, CancellationToken ct = default)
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
            DeviceConnection machine, List<HolidayGroupData> groups, int doorNo, CancellationToken ct = default)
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


        #region 结果映射与能力标注

        /// <summary>已知不支持时直接返回失败（不向设备发请求）。</summary>
        private DeviceResult? NotSupported(DeviceConnection machine, string capability, string operation)
            => _capabilities.IsKnownUnsupported(machine.MachineSN, capability)
                ? DeviceResult.Fail(
                    DeviceErrorCode.NotSupported,
                    $"设备 {machine.MachineSN} 不支持该能力（{capability}），已跳过",
                    operation)
                : null;

        /// <summary>把 SDK 返回形态映射为统一结果（业务失败也归入错误分类）。</summary>
        private DeviceResult Map<T>(
            DeviceConnection machine,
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
        private void TrackCapability(DeviceConnection machine, string? capability, DeviceErrorCode code)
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
