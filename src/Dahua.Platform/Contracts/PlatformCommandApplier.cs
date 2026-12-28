using DahuaMachineDocking.Sdk.DeviceOps;

namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>
    /// 平台同步命令 → 设备门面调用（统一编排单条命令的设备侧执行）
    ///
    /// <para>
    /// 只依赖 <see cref="IDeviceOperations"/> 与平台无关模型；直发模式与队列任务共用同一套执行逻辑，
    /// 设备侧调用顺序与成功判定保持与原两套同步实现一致。
    /// </para>
    /// </summary>
    public sealed class PlatformCommandApplier
    {
        private readonly IDeviceOperations _operations;
        private readonly IPlatformPolicy _policy;

        public PlatformCommandApplier(IDeviceOperations operations, IPlatformPolicy policy)
        {
            _operations = operations;
            _policy = policy;
        }

        /// <summary>应用一条人员同步命令</summary>
        public async Task<PersonSyncResult> ApplyPersonAsync(
            DeviceConnection machine, PersonSyncCommand cmd, CancellationToken ct = default)
        {
            if (cmd.Operation == PersonSyncOperation.Unknown)
            {
                return new PersonSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    Operation = cmd.Operation,
                    RawMethod = cmd.RawMethod,
                    AuthRuleProfile = cmd.AuthRuleProfile,
                    PersonType = cmd.PersonType,
                    Success = false,
                };
            }

            return cmd.AuthRuleProfile
                ? await ApplyAuthPersonAsync(machine, cmd, ct)
                : await ApplyNormalPersonAsync(machine, cmd, ct);
        }

        /// <summary>应用一条门禁同步命令</summary>
        public async Task<DoorSyncResult> ApplyDoorAsync(
            DeviceConnection machine, DoorSyncCommand cmd, CancellationToken ct = default)
        {
            try
            {
                if (cmd.Operation is not (1 or 2 or 3))
                {
                    return new DoorSyncResult
                    {
                        PlatformKey = cmd.PlatformKey,
                        Operation = cmd.Operation,
                        AuthRuleProfile = cmd.AuthRuleProfile,
                        Success = false,
                        FailureKind = DoorSyncFailureKind.InvalidOperation,
                        ErrorMessage = $"不支持的操作类型：{cmd.Operation}",
                    };
                }

                if (cmd.AuthRuleProfile)
                {
                    return await ApplyAuthDoorAsync(machine, cmd, ct);
                }

                return await ApplyNormalDoorAsync(machine, cmd, ct);
            }
            catch (Exception ex)
            {
                LogHelper.Platform.Error($"machineSn：{machine.MachineSN}；门禁同步异常", ex);
                return new DoorSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    Operation = cmd.Operation,
                    AuthRuleProfile = cmd.AuthRuleProfile,
                    Success = false,
                    FailureKind = DoorSyncFailureKind.Exception,
                    ErrorMessage = ex.Message,
                };
            }
        }

        /// <summary>应用一条请假/请假恢复同步命令</summary>
        public async Task<LeaveSyncResult> ApplyLeaveAsync(
            DeviceConnection machine, LeaveSyncCommand cmd, CancellationToken ct = default)
        {
            string prefix = _policy.TryToDeviceUserPrefix(cmd.PersonType);
            string userId = $"{prefix}{cmd.PersonId}-{machine.MachineSN}";

            var person = new Person
            {
                PersonType = cmd.PersonType,
                PersonId = cmd.PersonId,
                PersonName = cmd.PersonName,
                BeginTime = cmd.BeginTime,
                EndTime = cmd.EndTime,
                PlanTemplateNo = cmd.PlanTemplateNo,
                ValidEnable = cmd.ValidEnable,
                HolidayGroupCode = cmd.HolidayGroupCode,
            };

            try
            {
                var result = await _operations.SetPersonValidityAsync(machine, person, userId, ct);
                return new LeaveSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    AuthRuleProfile = cmd.AuthRuleProfile,
                    Success = result.Success,
                    Retryable = result.Retryable,
                    ErrorMessage = result.Message,
                };
            }
            catch (Exception ex)
            {
                LogHelper.Platform.Error($"MachineSN：{machine.MachineSN}，请假同步异常：", ex);
                return new LeaveSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    AuthRuleProfile = cmd.AuthRuleProfile,
                    Success = false,
                    Retryable = false,
                    ErrorMessage = ex.Message,
                };
            }
        }

        #region 人员（普通同步口径）

        private async Task<PersonSyncResult> ApplyNormalPersonAsync(
            DeviceConnection machine, PersonSyncCommand cmd, CancellationToken ct)
        {
            string prefix = _policy.TryToDeviceUserPrefix(cmd.PersonType);
            var person = ToPersonData(cmd);

            return cmd.Operation switch
            {
                PersonSyncOperation.Delete => await NormalDeletePersonAsync(machine, prefix, cmd, person, ct),
                PersonSyncOperation.Update => await NormalUpdatePersonAsync(machine, prefix, cmd, person, ct),
                _ => await NormalAddPersonAsync(machine, prefix, cmd, person, ct),
            };
        }

        private static PersonData ToPersonData(PersonSyncCommand cmd)
        {
            return new PersonData
            {
                DataId = int.TryParse(cmd.PlatformKey, out var dataId) ? dataId : 0,
                PersonId = cmd.PersonId,
                Name = cmd.Name,
                Sex = cmd.Sex,
                ClassId = cmd.ClassId,
                Code = cmd.Code,
                ChildName = cmd.ChildName,
                Relationship = cmd.Relationship,
                Door = cmd.Door,
                HolidayGroupCode = cmd.HolidayGroupCode?.ToList() ?? [],
                CardId = cmd.CardId ?? string.Empty,
                OldCardId = cmd.OldCardId,
                PhotoUrl = cmd.PhotoUrl ?? string.Empty,
                UpdatePhoto = cmd.UpdatePhoto,
                Method = cmd.Operation switch
                {
                    PersonSyncOperation.Update => PersonMethod.Update,
                    PersonSyncOperation.Delete => PersonMethod.Delete,
                    _ => PersonMethod.Add,
                },
            };
        }

        private static PersonSyncResult NormalResult(
            PersonSyncCommand cmd, bool success, bool retryable, List<returnErrorModel> errors)
        {
            return new PersonSyncResult
            {
                PlatformKey = cmd.PlatformKey,
                Operation = cmd.Operation,
                RawMethod = cmd.RawMethod,
                AuthRuleProfile = false,
                PersonType = cmd.PersonType,
                Success = success,
                Retryable = retryable,
                Issues = errors.Select(e => new PersonSyncIssue { Message = e.Err, ErrorCode = e.ErrCode }).ToList(),
            };
        }

        private async Task<PersonSyncResult> NormalDeletePersonAsync(
            DeviceConnection machine, string prefix, PersonSyncCommand cmd, PersonData person, CancellationToken ct)
        {
            var errors = new List<returnErrorModel>();
            try
            {
                var result = await _operations.DeletePersonAsync(
                    machine, $"{prefix}{cmd.PersonId}-{machine.MachineSN}", person, ct);
                if (result.Success)
                {
                    return NormalResult(cmd, true, result.Retryable, errors);
                }

                var data = result.Data;
                if (data != null && data.Count > 0)
                {
                    errors.AddRange(data);
                }
                else
                {
                    errors.Add(new returnErrorModel
                    {
                        DataId = person.DataId,
                        Err = result.Message ?? "删除失败",
                        ErrCode = 0,
                    });
                }

                return NormalResult(cmd, false, result.Retryable, errors);
            }
            catch (Exception ex)
            {
                LogHelper.Platform.Error($"machineSn：{machine.MachineSN}；删除人员: {prefix + person.PersonId}", ex);
                return NormalResult(cmd, false, false, errors);
            }
        }

        private async Task<PersonSyncResult> NormalAddPersonAsync(
            DeviceConnection machine, string prefix, PersonSyncCommand cmd, PersonData person, CancellationToken ct)
        {
            var tempIdList = new List<returnErrorModel>();
            bool lb = false;
            bool retryable = false;

            try
            {
                string szuserId = prefix + person.PersonId.ToString() + "-" + machine.MachineSN;
                bool isSuccess = false;
                var ret1 = false;

                var personResult = await _operations.IssuePersonAsync(
                    machine, $"{prefix}{person.PersonId}-{machine.MachineSN}", person, ct);
                retryable |= personResult.Retryable;
                ret1 = personResult.Success;
                if (personResult.Success && personResult.Data != null)
                {
                    tempIdList.AddRange(personResult.Data);
                }
                else if (!personResult.Success)
                {
                    tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = personResult.Message ?? "人员基本信息下发失败" });
                }

                if (!string.IsNullOrEmpty(person.CardId) && ret1)
                {
                    var cardResult = await _operations.IssueCardAsync(machine, person.CardId, szuserId, ct);
                    retryable |= cardResult.Retryable;
                    ret1 = ret1 && cardResult.Success;
                    if (!ret1)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = cardResult.Message ?? "卡下发失败" });
                    }
                }

                bool ret2 = false;
                if (ret1 && person.PhotoUrl != "" && person.UpdatePhoto)
                {
                    var faceResult = await _operations.IssueFaceAsync(machine, szuserId, person.PhotoUrl, ct);
                    retryable |= faceResult.Retryable;
                    ret2 = faceResult.Success;

                    isSuccess = ret2;
                    if (!isSuccess)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = faceResult.Message ?? "人脸下发失败" });
                    }
                }

                // 既有成功判定语义保持不变（仅人脸成功时 isSuccess 为 true）
                if (isSuccess)
                {
                    tempIdList.RemoveAll(w => w.DataId == person.DataId);

                    if (person.UpdatePhoto == true && ret2 == true)
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                    else if (person.UpdatePhoto == true && (ret1 && ret2))
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                    else if (person.UpdatePhoto == false && !string.IsNullOrEmpty(person.CardId) && ret1)
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                    else if (!string.IsNullOrEmpty(person.CardId) && ret1)
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                    else if (ret1 && !person.UpdatePhoto && string.IsNullOrEmpty(person.CardId))
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                }

                return NormalResult(cmd, isSuccess, retryable, tempIdList);
            }
            catch (Exception ex)
            {
                LogHelper.Platform.Error($"machineSn：{machine.MachineSN}；添加人员: {prefix + person.PersonId}", ex);
                return NormalResult(cmd, lb, false, tempIdList);
            }
        }

        private async Task<PersonSyncResult> NormalUpdatePersonAsync(
            DeviceConnection machine, string prefix, PersonSyncCommand cmd, PersonData person, CancellationToken ct)
        {
            List<returnErrorModel> tempIdList = [];
            bool isSuccess = false;
            bool retryable = false;

            try
            {
                string szuserId = prefix + person.PersonId.ToString() + "-" + machine.MachineSN;

                var ret1 = false;
                var personResult = await _operations.IssuePersonAsync(
                    machine, $"{prefix}{person.PersonId}-{machine.MachineSN}", person, ct);
                retryable |= personResult.Retryable;
                ret1 = personResult.Success;
                if (!string.IsNullOrWhiteSpace(person.OldCardId))
                {
                    var deleteCardResult = await _operations.DeleteCardAsync(machine, person.OldCardId, ct);
                    retryable |= deleteCardResult.Retryable;
                }

                if (!string.IsNullOrEmpty(person.CardId) && ret1)
                {
                    var cardResult = await _operations.IssueCardAsync(machine, person.CardId, szuserId, ct);
                    retryable |= cardResult.Retryable;
                    ret1 = ret1 && cardResult.Success;
                    if (!ret1)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = cardResult.Message ?? "卡下发失败" });
                    }
                }

                bool ret2 = false;
                if (ret1 && person.PhotoUrl != "" && person.UpdatePhoto)
                {
                    var faceResult = await _operations.IssueFaceAsync(machine, szuserId, person.PhotoUrl, ct);
                    retryable |= faceResult.Retryable;
                    ret2 = faceResult.Success;

                    isSuccess = ret2;
                    if (!isSuccess)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = faceResult.Message ?? "人脸下发失败" });
                    }
                }

                if (isSuccess)
                {
                    tempIdList.RemoveAll(w => w.DataId == person.DataId);

                    if (person.UpdatePhoto == true && ret2 == true)
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                    else if (person.UpdatePhoto == true && (ret1 && ret2))
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                    else if (person.UpdatePhoto == false && !string.IsNullOrEmpty(person.CardId) && ret1)
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                    else if (!string.IsNullOrEmpty(person.CardId) && ret1)
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                    else if (ret1 && !person.UpdatePhoto && string.IsNullOrEmpty(person.CardId))
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                }

                // 既有语义：修改人员固定返回成功（仅异常时失败）
                return NormalResult(cmd, true, retryable, tempIdList);
            }
            catch (Exception ex)
            {
                LogHelper.Platform.Error($"machineSn：{machine.MachineSN}；更新人员: {prefix + person.PersonId}", ex);
                return NormalResult(cmd, false, false, tempIdList);
            }
        }

        #endregion

        #region 人员（认证规则口径）

        private async Task<PersonSyncResult> ApplyAuthPersonAsync(
            DeviceConnection machine, PersonSyncCommand cmd, CancellationToken ct)
        {
            if (cmd.Operation == PersonSyncOperation.Delete)
            {
                string prefix = _policy.TryToDeviceUserPrefix(cmd.PersonType);
                var person = new PersonData { PersonId = cmd.PersonId };
                try
                {
                    var result = await _operations.DeletePersonAsync(
                        machine, $"{prefix}{cmd.PersonId}-{machine.MachineSN}", person, ct);
                    return new PersonSyncResult
                    {
                        PlatformKey = cmd.PlatformKey,
                        Operation = cmd.Operation,
                        RawMethod = cmd.RawMethod,
                        AuthRuleProfile = true,
                        PersonType = cmd.PersonType,
                        Success = result.Success,
                        Retryable = result.Retryable,
                        ErrorMessage = string.Empty,
                        SourceIdList = cmd.SourceIdList,
                        SourceIdList1 = cmd.SourceIdList1,
                    };
                }
                catch (Exception ex)
                {
                    LogHelper.Platform.Error($"MachineSN：{machine.MachineSN}， DeletePerson：", ex);
                    return new PersonSyncResult
                    {
                        PlatformKey = cmd.PlatformKey,
                        Operation = cmd.Operation,
                        RawMethod = cmd.RawMethod,
                        AuthRuleProfile = true,
                        PersonType = cmd.PersonType,
                        Success = false,
                        ErrorMessage = "删除失败",
                        SourceIdList = cmd.SourceIdList,
                        SourceIdList1 = cmd.SourceIdList1,
                    };
                }
            }

            string userId = $"{_policy.TryToDeviceUserPrefix(cmd.PersonType)}{cmd.PersonId}-{machine.MachineSN}";
            var input = new DevicePersonApplyInput
            {
                DeviceUserId = userId,
                Name = cmd.Name,
                DoorCode = cmd.DoorCode ?? string.Empty,
                HolidayPeriodCode = cmd.HolidayPeriodCode,
                CardId = cmd.CardId,
                PhotoUrl = cmd.PhotoUrl,
            };

            try
            {
                var result = await _operations.ApplyPersonAsync(machine, input, ct);
                if (!result.Success)
                {
                    return new PersonSyncResult
                    {
                        PlatformKey = cmd.PlatformKey,
                        Operation = cmd.Operation,
                        RawMethod = cmd.RawMethod,
                        AuthRuleProfile = cmd.AuthRuleProfile,
                        PersonType = cmd.PersonType,
                        Success = false,
                        Retryable = result.Retryable,
                        ErrorMessage = result.Message,
                        SourceIdList = cmd.SourceIdList,
                        SourceIdList1 = cmd.SourceIdList1,
                    };
                }

                var detail = ToPersonSyncDetail(result.Data);
                return new PersonSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    Operation = cmd.Operation,
                    RawMethod = cmd.RawMethod,
                    AuthRuleProfile = cmd.AuthRuleProfile,
                    PersonType = cmd.PersonType,
                    Success = detail.Success,
                    InfoResult = detail.InfoResult,
                    CardResult = detail.CardResult,
                    FaceResult = detail.FaceResult,
                    SourceIdList = cmd.SourceIdList,
                    SourceIdList1 = cmd.SourceIdList1,
                };
            }
            catch (Exception ex)
            {
                LogHelper.Platform.Error($"MachineSN：{machine.MachineSN}， AddPersonAsync：", ex);
                return new PersonSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    Operation = cmd.Operation,
                    RawMethod = cmd.RawMethod,
                    AuthRuleProfile = cmd.AuthRuleProfile,
                    PersonType = cmd.PersonType,
                    Success = false,
                    SourceIdList = cmd.SourceIdList,
                    SourceIdList1 = cmd.SourceIdList1,
                };
            }
        }

        /// <summary>底座通用三发明细 → 平台人员同步明细</summary>
        private static PersonSyncDetail ToPersonSyncDetail(DevicePersonApplyDetail? detail)
        {
            if (detail is null) return new PersonSyncDetail();
            return new PersonSyncDetail
            {
                Success = detail.Success,
                InfoResult = ToPersonDetailResult(detail.InfoResult),
                CardResult = ToPersonDetailResult(detail.CardResult),
                FaceResult = ToPersonDetailResult(detail.FaceResult),
            };
        }

        private static PersonDetailResult? ToPersonDetailResult(DevicePersonDetailResult? result)
            => result is null ? null : new PersonDetailResult
            {
                Success = result.Success,
                ErrorMessage = result.ErrorMessage,
            };

        #endregion

        #region 门禁

        private static DoorData CreateDeleteDoorData(int groupId) => new()
        {
            groupID = groupId,
            name = groupId.ToString(),
            fromTime1 = "00:00:00",
            toTime1 = "00:01:00",
            fromTime2 = string.Empty,
            toTime2 = string.Empty,
            fromTime3 = string.Empty,
            toTime3 = string.Empty,
            fromTime4 = string.Empty,
            toTime4 = string.Empty,
        };

        private async Task<DoorSyncResult> ApplyNormalDoorAsync(
            DeviceConnection machine, DoorSyncCommand cmd, CancellationToken ct)
        {
            if (cmd.Operation == 3)
            {
                var deleteData = CreateDeleteDoorData(cmd.GroupCode);
                var deleteResult = await _operations.SetDoorTimeAsync(machine, deleteData, ct);
                return new DoorSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    Operation = cmd.Operation,
                    AuthRuleProfile = false,
                    Success = deleteResult.Success,
                    Retryable = deleteResult.Retryable,
                    FailureKind = deleteResult.Success ? DoorSyncFailureKind.None : DoorSyncFailureKind.DeviceFailure,
                    ErrorMessage = deleteResult.Success ? null : "设置计划模板或者设置计划时间失败",
                };
            }

            // 既有字段错配（fromTime3=toTime2 / fromTime4=fromTime3）保持原样
            var doorData = new DoorData
            {
                groupID = cmd.GroupCode,
                name = cmd.GroupCode.ToString(),
                method = cmd.Operation,
                TimePeriods = cmd.TimePeriods,
                fromTime1 = cmd.FromTime1,
                toTime1 = cmd.ToTime1,
                fromTime2 = cmd.FromTime2,
                fromTime3 = cmd.ToTime2,
                fromTime4 = cmd.FromTime3,
                toTime2 = cmd.ToTime2,
                toTime3 = cmd.ToTime3,
                toTime4 = cmd.ToTime4,
            };

            var result = await _operations.SetDoorTimeAsync(machine, doorData, ct);
            return new DoorSyncResult
            {
                PlatformKey = cmd.PlatformKey,
                Operation = cmd.Operation,
                AuthRuleProfile = false,
                Success = result.Success,
                Retryable = result.Retryable,
                FailureKind = result.Success ? DoorSyncFailureKind.None : DoorSyncFailureKind.DeviceFailure,
                ErrorMessage = result.Success ? null : "设置计划模板或者设置计划时间失败",
            };
        }

        private async Task<DoorSyncResult> ApplyAuthDoorAsync(
            DeviceConnection machine, DoorSyncCommand cmd, CancellationToken ct)
        {
            if (cmd.Operation == 3)
            {
                var deleteData = CreateDeleteDoorData(cmd.GroupCode);
                var deleteResult = await _operations.SetDoorTimeAsync(machine, deleteData, ct);
                return new DoorSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    Operation = cmd.Operation,
                    AuthRuleProfile = true,
                    Success = deleteResult.Success,
                    Retryable = deleteResult.Retryable,
                    FailureKind = deleteResult.Success ? DoorSyncFailureKind.None : DoorSyncFailureKind.DeviceFailure,
                    ErrorMessage = deleteResult.Success ? null : "设置计划模板或者设置计划时间失败",
                };
            }

            var doorData = new DoorData
            {
                groupID = cmd.GroupCode,
                name = cmd.GroupCode.ToString(),
                method = cmd.Operation,
                TimePeriods = cmd.TimePeriods,
                HolidayGroupDatas = cmd.HolidayGroupDatas,
            };

            var timeResult = await _operations.SetDoorTimeWithDetailAsync(machine, doorData, ct);
            var ret = timeResult.Success;
            var timeDetail = timeResult.Data ?? new DoorIssueDetail();

            var holidayResult = await _operations.SetDoorHolidayWithDetailAsync(machine, cmd.HolidayGroupDatas, cmd.GroupCode, ct);
            var holidayRet = holidayResult.Success;
            var holidayDetails = holidayResult.Data ?? new List<HolidayIssueDetail>();

            var success = ret && holidayRet;

            return new DoorSyncResult
            {
                PlatformKey = cmd.PlatformKey,
                Operation = cmd.Operation,
                AuthRuleProfile = true,
                Success = success,
                Retryable = !success && (timeResult.Retryable || holidayResult.Retryable),
                FailureKind = success ? DoorSyncFailureKind.None : DoorSyncFailureKind.DeviceFailure,
                TimeDetail = ToDoorOperationIssue(timeDetail),
                HolidayDetails = holidayDetails.Select(ToHolidayGroupOperationIssue).ToList(),
            };
        }

        private static DoorOperationIssue ToDoorOperationIssue(DoorIssueDetail detail) => new()
        {
            Success = detail.Success,
            RequestContent = detail.RequestContent,
            PlainContent = detail.PlainContent,
            ResponseContent = detail.ResponseContent,
            ErrorMessage = detail.ErrorMessage,
        };

        private static HolidayGroupOperationIssue ToHolidayGroupOperationIssue(HolidayIssueDetail detail)
        {
            return new HolidayGroupOperationIssue
            {
                HolidayGroupNo = detail.HolidayGroupNo,
                Success = detail.Success,
                RequestContent = detail.RequestContent,
                ResponseContent = detail.ResponseContent,
                ErrorMessage = detail.ErrorMessage,
                Plans = detail.Plans.Select(p => new HolidayPlanOperationIssue
                {
                    HolidayPlanNo = p.HolidayPlanNo,
                    Success = p.Success,
                    RequestContent = p.RequestContent,
                    ResponseContent = p.ResponseContent,
                    ErrorMessage = p.ErrorMessage,
                }).ToList(),
            };
        }

        #endregion
    }
}
