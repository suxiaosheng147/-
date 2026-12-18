using DahuaMachineDocking.WebApi.Dtos;
using System.Web;
// 平台 DTO 与设备侧同名类型通过 alias 区分：本文件全部使用 KrDtos 别名前缀
using KrPersonData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.PersonData;
using KrPersonMethod = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.PersonMethod;
using KrTvSettings = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.tv_settings;
using KrSyncData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.SyncData;
using KrSyncPersonDataPage = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.SyncPersonDataPage;
using KrDoorData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.DoorData;
using KrAuthRuleDoorData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.AuthRuleDoorData;
using KrHaiKangLeaveSyncData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.HaiKangLeaveSyncData;
using KrLeaveSyncData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.LeaveSyncData;
using KrLeaveResetSyncData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.LeaveResetSyncData;
using KrGetAcsEventModel = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.GetAcsEventModel;
using KrReturnErrorModel = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.returnErrorModel;
using KrPutSyncPersonData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.PutSyncPersonData;
using KrPutSyncDoorData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.PutSyncDoorData;
using KrPutSyncLeaveData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.PutSyncLeaveData;
using KrPutDoorUpdateData = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.PutDoorUpdateData;
using KrErrInfo = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.ErrInfo;
using KrIssuePersonInfoResult = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.IssuePersonInfoResult;
using KrIssuePersonCardResult = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.IssuePersonCardResult;
using KrIssuePersonFaceResult = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.IssuePersonFaceResult;
using KrOperationDoorResult = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.OperationDoorResult;
using KrIssueCardDoorResult = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.IssueCardDoorResult;
using KrIssueCardHolidayGroup = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.IssueCardHolidayGroup;
using KrSetAcsEvent = DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos.SetAcsEvent;

namespace DahuaMachineDocking.WebApi.Services.Platform.KrSetting
{
    /// <summary>
    /// KrSetting 平台适配器：把 KR 平台协议（普通同步 / 认证规则两套接口）适配为统一平台契约
    /// </summary>
    public sealed class KrSettingPlatformIntegration : IPlatformIntegration
    {
        private sealed class KrOverviewState
        {
            public bool AuthRule { get; init; }
            public int ChildCount { get; init; }
            public int ParentCount { get; init; }
            public int StaffCount { get; init; }
        }

        private const string ResetBeginTime = "2017-08-01T17:30:08";
        private const string ResetEndTime = "2030-08-01T17:30:08";

        private readonly KrSettingOptions _options;
        private readonly KrPlatformApiClient _api;
        private readonly ILogger<KrSettingPlatformIntegration> _logger;

        public KrSettingPlatformIntegration(
            KrSettingOptions options,
            KrPlatformApiClient api,
            ILogger<KrSettingPlatformIntegration> logger)
        {
            _options = options;
            _api = api;
            _logger = logger;
        }

        /// <inheritdoc />
        public string ProviderId => _options.ProviderId;

        /// <inheritdoc />
        public bool HasRemoteServiceConfigUrl => !string.IsNullOrWhiteSpace(_options.RemoteServiceConfigUrl);

        #region 概览

        /// <inheritdoc />
        public async Task<PlatformSyncOverview> GetOverviewAsync(string machineSn, CancellationToken ct)
        {
            string modeUrl = _api.GetUrl(_options.IsAuthRuleBindMachine, machineSn, 1);
            string modeResponse = await _api.GetAsync(modeUrl, ct);
            if (string.IsNullOrWhiteSpace(modeResponse))
            {
                return EmptyOverview();
            }

            var modeSetting = JsonHepler.FromJson<KrPlatformDtos.UpdateData<bool>>(modeResponse);
            if (modeSetting == null)
            {
                return EmptyOverview();
            }

            return modeSetting.Data
                ? await GetAuthRuleOverviewAsync(machineSn, ct)
                : await GetNormalOverviewAsync(machineSn, ct);
        }

        private static PlatformSyncOverview EmptyOverview() => new()
        {
            Steps = [],
            ProviderState = null,
        };

        private async Task<PlatformSyncOverview> GetAuthRuleOverviewAsync(string machineSn, CancellationToken ct)
        {
            string url = _api.GetUrl(_options.PutInfoData, machineSn, 1);
            string response = await _api.GetAsync(url, ct);
            if (string.IsNullOrWhiteSpace(response))
            {
                return EmptyOverview();
            }

            var setting = JsonHepler.FromJson<KrPlatformDtos.UpdateData<KrSyncData>>(response);
            if (setting == null || !setting.Status || setting.Data == null)
            {
                return EmptyOverview();
            }

            var data = setting.Data;
            bool needInit = data.NeedInit;

            var steps = new List<PlatformSyncStep>();
            if (data.DoorCount > 0 && !needInit)
            {
                steps.Add(PlatformSyncStep.Door);
            }
            if (data.AuthRulePersonData > 0 && !needInit)
            {
                steps.Add(PlatformSyncStep.Person);
            }
            steps.Add(PlatformSyncStep.AcsEvent);
            if (data.LeaveResetSyncCount > 0 && !needInit)
            {
                steps.Add(PlatformSyncStep.LeaveReset);
            }
            if (data.LeaveSyncCount > 0 && !needInit)
            {
                steps.Add(PlatformSyncStep.LeaveSync);
            }

            return new PlatformSyncOverview
            {
                NeedInit = needInit,
                PersonCount = data.AuthRulePersonData,
                DoorCount = data.DoorCount,
                LeaveSyncCount = data.LeaveSyncCount,
                LeaveResetSyncCount = data.LeaveResetSyncCount,
                Steps = steps,
                ProviderState = new KrOverviewState { AuthRule = true },
            };
        }

        private async Task<PlatformSyncOverview> GetNormalOverviewAsync(string machineSn, CancellationToken ct)
        {
            string url = _api.GetUrl(_options.UpdateInfoUrl, machineSn);
            string response = await _api.GetAsync(url, ct);
            if (string.IsNullOrWhiteSpace(response))
            {
                return EmptyOverview();
            }

            var setting = JsonHepler.FromJson<KrPlatformDtos.UpdateData<KrTvSettings>>(response);
            if (setting == null || !setting.Status || setting.Data == null)
            {
                return EmptyOverview();
            }

            var data = setting.Data;
            bool needInit = data.needInit;

            var steps = new List<PlatformSyncStep>();
            if (data.childCount > 0 || data.parentCount > 0 || data.staffCount > 0)
            {
                steps.Add(PlatformSyncStep.Person);
            }
            steps.Add(PlatformSyncStep.AcsEvent);
            if (!needInit)
            {
                if (data.doorCount > 0)
                {
                    steps.Add(PlatformSyncStep.Door);
                }
                if (data.LeaveSyncCount > 0)
                {
                    steps.Add(PlatformSyncStep.LeaveSync);
                }
                if (data.LeaveResetSyncCount > 0)
                {
                    steps.Add(PlatformSyncStep.LeaveReset);
                }
            }

            return new PlatformSyncOverview
            {
                NeedInit = needInit,
                PersonCount = data.childCount + data.parentCount + data.staffCount,
                DoorCount = data.doorCount,
                LeaveSyncCount = data.LeaveSyncCount,
                LeaveResetSyncCount = data.LeaveResetSyncCount,
                Steps = steps,
                ProviderState = new KrOverviewState
                {
                    AuthRule = false,
                    ChildCount = data.childCount,
                    ParentCount = data.parentCount,
                    StaffCount = data.staffCount,
                },
            };
        }

        #endregion

        #region 拉取人员

        /// <inheritdoc />
        public async IAsyncEnumerable<PersonBatch> PullPersonChangesAsync(
            string machineSn, PlatformSyncOverview overview,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            if (overview.ProviderState is not KrOverviewState state)
            {
                yield break;
            }

            if (state.AuthRule)
            {
                var authCommands = await PullAuthPersonChangesAsync(machineSn, ct);
                if (authCommands.Count > 0)
                {
                    yield return new PersonBatch
                    {
                        PersonType = authCommands[0].PersonType,
                        Commands = authCommands,
                    };
                }
                yield break;
            }

            // 普通同步：按类别逐一产出批次（恢复原 SortOperationAsync 的类别粒度）
            if (state.ChildCount > 0)
            {
                var batch = await FetchNormalPersonsAsync("01", _options.StudentUpdateDataUrl, machineSn, ct);
                if (batch.Count > 0)
                {
                    yield return new PersonBatch { PersonType = "01", Commands = batch };
                }
            }
            if (state.ParentCount > 0)
            {
                var batch = await FetchNormalPersonsAsync("02", _options.ParentUpdateDataUrl, machineSn, ct);
                if (batch.Count > 0)
                {
                    yield return new PersonBatch { PersonType = "02", Commands = batch };
                }
            }
            if (state.StaffCount > 0)
            {
                var batch = await FetchNormalPersonsAsync("03", _options.StaffUpdateDataUrl, machineSn, ct);
                if (batch.Count > 0)
                {
                    yield return new PersonBatch { PersonType = "03", Commands = batch };
                }
            }
        }

        private async Task<List<PersonSyncCommand>> FetchNormalPersonsAsync(
            string personType, string baseUrl, string machineSn, CancellationToken ct)
        {
            var list = new List<PersonSyncCommand>();
            string url = _api.GetUrl(baseUrl, machineSn, _options.RecordNumber);
            string response = await _api.GetAsync(url, ct);
            if (string.IsNullOrWhiteSpace(response))
            {
                return list;
            }

            var updateData = JsonHepler.FromJson<KrPlatformDtos.UpdateData<List<KrPersonData>>>(response);
            if (updateData == null || !updateData.Status || updateData.Data == null)
            {
                return list;
            }

            // 同类别内按 删除 → 新增 → 更新 处理
            foreach (var p in updateData.Data.Where(x => x.Method == KrPersonMethod.Delete))
            {
                list.Add(ToNormalPersonCommand(p, personType));
            }
            foreach (var p in updateData.Data.Where(x => x.Method == KrPersonMethod.Add))
            {
                list.Add(ToNormalPersonCommand(p, personType));
            }
            foreach (var p in updateData.Data.Where(x => x.Method == KrPersonMethod.Update))
            {
                list.Add(ToNormalPersonCommand(p, personType));
            }

            return list;
        }

        private static PersonSyncCommand ToNormalPersonCommand(KrPersonData p, string personType)
        {
            return new PersonSyncCommand
            {
                Operation = p.Method switch
                {
                    KrPersonMethod.Add => PersonSyncOperation.Add,
                    KrPersonMethod.Update => PersonSyncOperation.Update,
                    KrPersonMethod.Delete => PersonSyncOperation.Delete,
                    _ => PersonSyncOperation.Unknown,
                },
                RawMethod = (int)p.Method,
                AuthRuleProfile = false,
                PlatformKey = p.DataId.ToString(),
                PersonType = personType,
                PersonId = p.PersonId,
                Name = p.Name ?? string.Empty,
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
        }

        private async Task<IReadOnlyList<PersonSyncCommand>> PullAuthPersonChangesAsync(
            string machineSn, CancellationToken ct)
        {
            string url = _api.GetUrl(_options.SyncPersonData, machineSn, _options.RecordNumber);
            string response = await _api.GetAsync(url, ct);
            if (string.IsNullOrWhiteSpace(response))
            {
                return [];
            }

            var updateData = JsonHepler.FromJson<KrPlatformDtos.UpdateData<List<KrSyncPersonDataPage>>>(response);
            if (updateData == null || !updateData.Status || updateData.Data == null || updateData.Data.Count == 0)
            {
                return [];
            }

            var list = new List<PersonSyncCommand>(updateData.Data.Count);
            foreach (var item in updateData.Data)
            {
                int method = item.Method ?? 0;
                list.Add(new PersonSyncCommand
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
                    PlatformKey = item.Id.ToString(),
                    PersonType = item.PersonType ?? string.Empty,
                    PersonId = item.PersonId ?? 0,
                    Name = item.PersonName ?? string.Empty,
                    DoorCode = item.DoorCode,
                    HolidayGroupCode = item.HolidayGroupCode,
                    HolidayPeriodCode = item.HolidayPeriodCode,
                    CardId = item.CardId,
                    PhotoUrl = item.Pic,
                    UpdatePhoto = item.IsUpdatePic,
                    SourceIdList = item.SourceId_List,
                    SourceIdList1 = item.SourceId_List1,
                });
            }

            return list;
        }

        #endregion

        #region 拉取门禁

        /// <inheritdoc />
        public async Task<IReadOnlyList<DoorSyncCommand>> PullDoorChangesAsync(
            string machineSn, PlatformSyncOverview overview, CancellationToken ct)
        {
            if (overview.ProviderState is not KrOverviewState state)
            {
                return [];
            }

            return state.AuthRule
                ? await PullAuthDoorChangesAsync(machineSn, ct)
                : await PullNormalDoorChangesAsync(machineSn, ct);
        }

        private async Task<IReadOnlyList<DoorSyncCommand>> PullNormalDoorChangesAsync(
            string machineSn, CancellationToken ct)
        {
            string url = _api.GetUrl(_options.DoorUpdateDataUrl, machineSn, 1);
            string response = await _api.GetAsync(url, ct);
            if (string.IsNullOrWhiteSpace(response))
            {
                return [];
            }

            var updateData = JsonHepler.FromJson<KrPlatformDtos.UpdateData<List<KrDoorData>>>(response);
            if (updateData == null || !updateData.Status || updateData.Data == null || updateData.Data.Count == 0)
            {
                return [];
            }

            var list = new List<DoorSyncCommand>(updateData.Data.Count);
            foreach (var item in updateData.Data)
            {
                list.Add(new DoorSyncCommand
                {
                    AuthRuleProfile = false,
                    Operation = item.method,
                    PlatformKey = item.dataId.ToString(),
                    GroupCode = item.groupID,
                    Name = item.name ?? string.Empty,
                    TimePeriods = ToDeviceTimePeriods(item.TimePeriods),
                    HolidayGroupDatas = [],
                    FromTime1 = item.fromTime1 ?? string.Empty,
                    ToTime1 = item.toTime1 ?? string.Empty,
                    FromTime2 = item.fromTime2 ?? string.Empty,
                    ToTime2 = item.toTime2 ?? string.Empty,
                    FromTime3 = item.fromTime3 ?? string.Empty,
                    ToTime3 = item.toTime3 ?? string.Empty,
                    FromTime4 = item.fromTime4 ?? string.Empty,
                    ToTime4 = item.toTime4 ?? string.Empty,
                });
            }

            return list;
        }

        private static List<DahuaMachineDocking.WebApi.Dtos.DeviceModels.TimePeriod> ToDeviceTimePeriods(
            IReadOnlyList<KrPlatformDtos.TimePeriod>? source)
        {
            if (source == null) return [];
            return source.Select(p => new DahuaMachineDocking.WebApi.Dtos.DeviceModels.TimePeriod
            {
                Week = p.Week,
                FromTime1 = p.FromTime1, ToTime1 = p.ToTime1,
                FromTime2 = p.FromTime2, ToTime2 = p.ToTime2,
                FromTime3 = p.FromTime3, ToTime3 = p.ToTime3,
                FromTime4 = p.FromTime4, ToTime4 = p.ToTime4,
                FromTime5 = p.FromTime5, ToTime5 = p.ToTime5,
                FromTime6 = p.FromTime6, ToTime6 = p.ToTime6,
                FromTime7 = p.FromTime7, ToTime7 = p.ToTime7,
                FromTime8 = p.FromTime8, ToTime8 = p.ToTime8,
            }).ToList();
        }

        private static List<DahuaMachineDocking.WebApi.Dtos.DeviceModels.HolidayGroupData> ToDeviceHolidayGroups(
            IReadOnlyList<KrPlatformDtos.HolidayGroupData>? source)
        {
            if (source == null) return [];
            return source.Select(g => new DahuaMachineDocking.WebApi.Dtos.DeviceModels.HolidayGroupData
            {
                HolidayGroupNo = g.HolidayGroupNo,
                Enabled = g.Enabled,
                GroupName = g.GroupName,
                HolidayPeriodData = (g.HolidayPeriodData ?? []).Select(p =>
                    new DahuaMachineDocking.WebApi.Dtos.DeviceModels.HolidayPeriodData
                    {
                        HolidayPlanNo = p.HolidayPlanNo,
                        StartDate = p.StartDate,
                        EndDate = p.EndDate,
                        FromTime1 = p.FromTime1, ToTime1 = p.ToTime1,
                        FromTime2 = p.FromTime2, ToTime2 = p.ToTime2,
                        FromTime3 = p.FromTime3, ToTime3 = p.ToTime3,
                        FromTime4 = p.FromTime4, ToTime4 = p.ToTime4,
                    }).ToList(),
            }).ToList();
        }

        private async Task<IReadOnlyList<DoorSyncCommand>> PullAuthDoorChangesAsync(
            string machineSn, CancellationToken ct)
        {
            string url = _api.GetUrl(_options.SyncDoorData, machineSn, 15);
            string response = await _api.GetAsync(url, ct);
            if (string.IsNullOrWhiteSpace(response))
            {
                return [];
            }

            var updateData = JsonHepler.FromJson<KrPlatformDtos.UpdateData<List<KrAuthRuleDoorData>>>(response);
            if (updateData == null || !updateData.Status || updateData.Data == null || updateData.Data.Count == 0)
            {
                return [];
            }

            var list = new List<DoorSyncCommand>(updateData.Data.Count);
            foreach (var item in updateData.Data)
            {
                list.Add(new DoorSyncCommand
                {
                    AuthRuleProfile = true,
                    Operation = item.Method,
                    PlatformKey = item.Id.ToString(),
                    GroupCode = item.Code,
                    Name = item.Name ?? string.Empty,
                    TimePeriods = ToDeviceTimePeriods(item.TimePeriods),
                    HolidayGroupDatas = ToDeviceHolidayGroups(item.HolidayGroupDatas),
                });
            }

            return list;
        }

        #endregion

        #region 拉取请假

        /// <inheritdoc />
        public async Task<IReadOnlyList<LeaveSyncCommand>> PullLeaveChangesAsync(
            string machineSn, bool reset, PlatformSyncOverview overview, CancellationToken ct)
        {
            if (overview.ProviderState is not KrOverviewState state)
            {
                return [];
            }

            return state.AuthRule
                ? await PullAuthLeaveChangesAsync(machineSn, reset, ct)
                : await PullNormalLeaveChangesAsync(machineSn, reset, ct);
        }

        private async Task<IReadOnlyList<LeaveSyncCommand>> PullNormalLeaveChangesAsync(
            string machineSn, bool reset, CancellationToken ct)
        {
            string baseUrl = reset ? _options.LeaveResetSyncDatas : _options.LeaveSyncDatas;
            string url = _api.GetUrl(baseUrl, machineSn, _options.RecordNumber);
            string response = await _api.GetAsync(url, ct);
            if (string.IsNullOrWhiteSpace(response))
            {
                return [];
            }

            var setting = JsonHepler.FromJson<KrPlatformDtos.UpdateData<List<KrHaiKangLeaveSyncData>>>(response);
            if (setting == null || setting.Data == null)
            {
                return [];
            }

            var list = new List<LeaveSyncCommand>(setting.Data.Count);
            foreach (var item in setting.Data)
            {
                list.Add(new LeaveSyncCommand
                {
                    AuthRuleProfile = false,
                    Reset = reset,
                    PlatformKey = item.Id.ToString(),
                    PersonType = item.PersonType ?? string.Empty,
                    PersonId = item.PersonId,
                    PersonName = item.PersonName ?? string.Empty,
                    BeginTime = reset ? ResetBeginTime : (item.BeginTime ?? string.Empty),
                    EndTime = reset ? ResetEndTime : (item.EndTime ?? string.Empty),
                    PlanTemplateNo = item.PlanTemplateNo ?? string.Empty,
                    ValidEnable = !reset,
                    HolidayGroupCode = item.HolidayGroupCode ?? [],
                });
            }

            return list;
        }

        private async Task<IReadOnlyList<LeaveSyncCommand>> PullAuthLeaveChangesAsync(
            string machineSn, bool reset, CancellationToken ct)
        {
            if (reset)
            {
                string resetUrl = _api.GetUrl(_options.AuthRuleLeaveResetSyncDatasUrl, machineSn, _options.RecordNumber);
                string resetResponse = await _api.GetAsync(resetUrl, ct);
                if (string.IsNullOrWhiteSpace(resetResponse))
                {
                    return [];
                }

                var resetSetting = JsonHepler.FromJson<KrPlatformDtos.UpdateData<List<KrLeaveResetSyncData>>>(resetResponse);
                if (resetSetting == null || resetSetting.Data == null)
                {
                    return [];
                }

                return resetSetting.Data.Select(item => new LeaveSyncCommand
                {
                    AuthRuleProfile = true,
                    Reset = true,
                    PlatformKey = item.Id.ToString(),
                    PersonType = item.PersonType ?? string.Empty,
                    PersonId = item.PersonId,
                    PersonName = item.PersonName ?? string.Empty,
                    BeginTime = ResetBeginTime,
                    EndTime = ResetEndTime,
                    PlanTemplateNo = item.DoorCode ?? string.Empty,
                    ValidEnable = false,
                    HolidayGroupCode = item.HolidayGroupCode ?? [],
                }).ToList();
            }
            else
            {
                string syncUrl = _api.GetUrl(_options.AuthRuleLeaveSyncDatasUrl, machineSn, _options.RecordNumber);
                string syncResponse = await _api.GetAsync(syncUrl, ct);
                if (string.IsNullOrWhiteSpace(syncResponse))
                {
                    return [];
                }

                var syncSetting = JsonHepler.FromJson<KrPlatformDtos.UpdateData<List<KrLeaveSyncData>>>(syncResponse);
                if (syncSetting == null || syncSetting.Data == null)
                {
                    return [];
                }

                return syncSetting.Data.Select(item => new LeaveSyncCommand
                {
                    AuthRuleProfile = true,
                    Reset = false,
                    PlatformKey = item.Id.ToString(),
                    PersonType = item.PersonType ?? string.Empty,
                    PersonId = item.PersonId,
                    PersonName = item.PersonName ?? string.Empty,
                    BeginTime = item.BeginTime ?? string.Empty,
                    EndTime = item.EndTime ?? string.Empty,
                    PlanTemplateNo = item.DoorCode ?? string.Empty,
                    ValidEnable = true,
                    HolidayGroupCode = item.HolidayGroupCode ?? [],
                }).ToList();
            }
        }

        #endregion

        #region 拉取事件补传请求

        /// <inheritdoc />
        public async Task<AcsEventQuery?> PullAcsEventQueryAsync(string machineSn, CancellationToken ct)
        {
            string url = _api.GetUrl(_options.SyncAcsEventUrl, machineSn);
            string response = await _api.GetAsync(url, ct);
            if (string.IsNullOrWhiteSpace(response))
            {
                return null;
            }

            var setting = JsonHepler.FromJson<KrPlatformDtos.UpdateData<KrGetAcsEventModel>>(response);
            if (setting == null || !setting.Status || setting.Data == null)
            {
                return null;
            }

            var data = setting.Data;
            return new AcsEventQuery
            {
                Id = data.Id,
                StartTime = data.StartTime,
                EndTime = data.EndTime,
            };
        }

        #endregion

        #region 回执

        /// <inheritdoc />
        public async Task ReportInitAsync(string machineSn, CancellationToken ct)
        {
            string url = _api.GetUrl(_options.ReturnInitUrl, machineSn);
            await _api.PutAsync(url, null, ct);
        }

        /// <inheritdoc />
        public async Task ReportPersonsAsync(
            string machineSn, IReadOnlyList<PersonSyncResult> results, CancellationToken ct)
        {
            if (results.Count == 0)
            {
                return;
            }

            if (results[0].AuthRuleProfile)
            {
                await ReportAuthPersonsAsync(results, ct);
            }
            else
            {
                await ReportNormalPersonsAsync(machineSn, results, ct);
            }
        }

        private async Task ReportNormalPersonsAsync(
            string machineSn, IReadOnlyList<PersonSyncResult> results, CancellationToken ct)
        {
            if (results.Count == 0)
            {
                return;
            }

            // 编排器按类别逐批调用，本方法只处理单批（单 PersonType）
            string personType = results[0].PersonType;
            int returnDataType = personType switch
            {
                PersonTypes.Student => 3,
                PersonTypes.Parent => 4,
                PersonTypes.Staff => 8,
                _ => 0,
            };

            var successIds = results
                .Where(r => r.Success)
                .Select(r => r.PlatformKey)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct()
                .ToList();

            if (successIds.Count > 0)
            {
                string url = _api.GetReturnUrl(_options.ReturnDataUrl, machineSn, string.Join(",", successIds), returnDataType);
                await _api.PutAsync(url, null, ct);
            }

            var failures = new List<KrReturnErrorModel>();
            foreach (var r in results.Where(r => !r.Success))
            {
                int dataId = int.TryParse(r.PlatformKey, out var id) ? id : 0;
                if (r.Issues.Count > 0)
                {
                    foreach (var issue in r.Issues)
                    {
                        failures.Add(new KrReturnErrorModel
                        {
                            DataId = dataId,
                            Err = issue.Message ?? string.Empty,
                            ErrCode = issue.ErrorCode,
                        });
                    }
                }
                else
                {
                    failures.Add(new KrReturnErrorModel
                    {
                        DataId = dataId,
                        Err = r.ErrorMessage ?? "设备下发失败",
                        ErrCode = 0,
                    });
                }
            }

            if (failures.Count > 0)
            {
                string url = _api.GetReturnUrl(_options.ReturnErrorUrl, machineSn, null, returnDataType);
                await _api.PutAsync(url, failures, ct);
            }
        }

        private async Task ReportAuthPersonsAsync(IReadOnlyList<PersonSyncResult> results, CancellationToken ct)
        {
            var putList = new List<KrPutSyncPersonData>();

            foreach (var r in results)
            {
                bool ok = r.Success;
                bool unknown = r.Operation == PersonSyncOperation.Unknown;
                bool enqueueFailed = r.Issues.Any(i => i.Message == "加入下发队列失败");
                bool isDelete = r.Operation == PersonSyncOperation.Delete;

                int state = unknown ? 1 : (ok ? 3 : 2);
                string errorMessage;
                if (unknown)
                {
                    errorMessage = string.Empty;
                }
                else if (isDelete)
                {
                    errorMessage = ok ? string.Empty : (r.ErrorMessage ?? string.Empty);
                }
                else
                {
                    // 认证规则新增/修改失败原因通过三段明细下发，顶层 ErrorMessage 仅在入队失败时回填
                    errorMessage = enqueueFailed ? "加入下发队列失败" : string.Empty;
                }

                var infoResult = new KrIssuePersonInfoResult
                {
                    // 既有语义：删除操作的人员信息明细固定为默认（Success=false）
                    Success = r.InfoResult?.Success ?? (isDelete ? false : ok),
                    ErrorMessage = r.InfoResult?.ErrorMessage,
                };

                KrIssuePersonCardResult? cardResult = r.CardResult == null
                    ? null
                    : new KrIssuePersonCardResult
                    {
                        Success = r.CardResult.Success,
                        ErrorMessage = r.CardResult.ErrorMessage,
                    };

                KrIssuePersonFaceResult? faceResult = r.FaceResult == null
                    ? null
                    : new KrIssuePersonFaceResult
                    {
                        Success = r.FaceResult.Success,
                        ErrorMessage = r.FaceResult.ErrorMessage,
                    };

                putList.Add(new KrPutSyncPersonData
                {
                    Id = Guid.TryParse(r.PlatformKey, out var id) ? id : null,
                    State = state,
                    ErrorMessage = errorMessage,
                    IssuePersonInfoResult = infoResult,
                    IssuePersonCardResult = cardResult,
                    IssuePersonFaceResult = faceResult,
                    SourceId_List = r.SourceIdList,
                    SourceId_List1 = r.SourceIdList1,
                });
            }

            if (putList.Count > 0)
            {
                await _api.PutAsync(_options.SyncPersonData, putList, ct);
            }
        }

        /// <inheritdoc />
        public async Task ReportDoorsAsync(
            string machineSn, IReadOnlyList<DoorSyncResult> results, CancellationToken ct)
        {
            if (results.Count == 0)
            {
                return;
            }

            try
            {
                if (results[0].AuthRuleProfile)
                {
                    await ReportAuthDoorsAsync(machineSn, results, ct);
                }
                else
                {
                    await ReportNormalDoorsAsync(results, ct);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"设备{machineSn}同步门禁数据全局异常", ex);
            }
        }

        private async Task ReportNormalDoorsAsync(IReadOnlyList<DoorSyncResult> results, CancellationToken ct)
        {
            var successIds = new List<int>();
            var failures = new List<KrErrInfo>();

            foreach (var r in results)
            {
                int dataId = int.TryParse(r.PlatformKey, out var id) ? id : 0;

                if (r.Success)
                {
                    successIds.Add(dataId);
                    continue;
                }

                string err = r.FailureKind switch
                {
                    DoorSyncFailureKind.InvalidOperation => $"不支持的操作类型：{r.Operation}",
                    DoorSyncFailureKind.Exception => $"处理门禁数据时发生异常：{r.ErrorMessage}",
                    DoorSyncFailureKind.EnqueueFailed => "加入下发队列失败",
                    _ => "设置计划模板或者设置计划时间失败",
                };

                failures.Add(new KrErrInfo { DataId = dataId, Err = err });
            }

            if (successIds.Count == 0 && failures.Count == 0)
            {
                return;
            }

            var reportData = new KrPutDoorUpdateData
            {
                FailureData = failures,
                SuccessDataIds = successIds,
            };

            try
            {
                string response = await _api.PutAsync(_options.DoorUpdateDataUrl, reportData, ct);
                if (!string.IsNullOrWhiteSpace(response))
                {
                    var reportResult = JsonHepler.FromJson<KrPlatformDtos.UpdateData<bool>>(response);
                    LogHelper.Error($"上报结果 - 错误类型：{reportResult?.ErrType}");
                    LogHelper.Error($"上报结果 - 消息：{reportResult?.Message}");
                    LogHelper.Error($"上报结果 - 状态：{reportResult?.Status}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("上报门禁处理结果异常：", ex);
            }
        }

        private async Task ReportAuthDoorsAsync(
            string machineSn, IReadOnlyList<DoorSyncResult> results, CancellationToken ct)
        {
            var currentTime = DateTime.Now;
            var syncResultList = new List<KrPutSyncDoorData>();

            foreach (var r in results)
            {
                Guid id = Guid.TryParse(r.PlatformKey, out var parsed) ? parsed : Guid.Empty;

                if (r.FailureKind == DoorSyncFailureKind.InvalidOperation)
                {
                    LogHelper.Error($"设备{machineSn}门禁项{id}操作类型无效：{r.Operation}");
                    syncResultList.Add(CreateSyncResult(id, 1, $"不支持的操作类型：Method={r.Operation}", currentTime, 2));
                    continue;
                }

                bool isAddOrUpdate = r.Operation is 1 or 2;

                if (isAddOrUpdate && (r.TimeDetail != null || r.HolidayDetails != null))
                {
                    var operationDoorResult = BuildOperationDoorResult(r);
                    string operationDoorResultStr = JsonHepler.ToJson(operationDoorResult);
                    syncResultList.Add(new KrPutSyncDoorData
                    {
                        Id = id,
                        State = r.Success ? 3 : 2,
                        ErrorMessage = r.Success ? string.Empty : BuildDoorErrorMsg(r.TimeDetail, r.HolidayDetails),
                        ErrorNumber = r.Success ? 1 : 0,
                        ErrorTime = r.Success ? null : currentTime,
                        OperationDoorResult = HttpUtility.UrlEncode(operationDoorResultStr),
                    });
                    continue;
                }

                if (r.Success)
                {
                    syncResultList.Add(CreateSyncResult(id, 1, string.Empty, null, 3));
                }
                else
                {
                    string message = r.FailureKind switch
                    {
                        DoorSyncFailureKind.Exception => $"门禁项{id}处理异常",
                        DoorSyncFailureKind.EnqueueFailed => "加入下发队列失败",
                        _ => r.ErrorMessage ?? "设置计划模板或者设置计划时间失败",
                    };
                    syncResultList.Add(CreateSyncResult(id, 1, message, currentTime, 2));
                }
            }

            if (syncResultList.Count > 0)
            {
                string requestUrl = _api.GetUrl(_options.SyncDoorData, machineSn);
                await _api.PutAsync(requestUrl, syncResultList, ct);
            }
        }

        private static KrPutSyncDoorData CreateSyncResult(
            Guid id, int errorNumber, string errorMsg, DateTime? errorTime, int state)
        {
            return new KrPutSyncDoorData
            {
                Id = id,
                ErrorMessage = errorMsg,
                ErrorNumber = errorNumber,
                ErrorTime = errorTime,
                State = state,
            };
        }

        private static KrOperationDoorResult BuildOperationDoorResult(DoorSyncResult result)
        {
            var timeIssue = result.TimeDetail ?? new DoorOperationIssue();
            var holidayDetails = result.HolidayDetails ?? [];

            var operationDoorResult = new KrOperationDoorResult
            {
                Success = result.Success,
                IssueCardTemplateResult = ToIssueCardDoorResult(timeIssue),
                IssueTimePeriodResult = ToIssueCardDoorResult(timeIssue, BuildTimePeriodResult(timeIssue.PlainContent)),
            };

            if (holidayDetails.Count > 0)
            {
                operationDoorResult.IssueCardHoliday = [];
            }

            foreach (var holidayDetail in holidayDetails)
            {
                var holidayGroupResult = new KrIssueCardHolidayGroup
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
                    holidayGroupResult.IssueCardHolidayPlanResult!.Add(new KrIssueCardDoorResult
                    {
                        Success = planDetail.Success,
                        RequestXML = planDetail.RequestContent,
                        ResponseXML = planDetail.ResponseContent,
                        ErrorMessage = planDetail.ErrorMessage,
                    });
                }

                operationDoorResult.IssueCardHoliday!.Add(holidayGroupResult);
            }

            return operationDoorResult;
        }

        private static KrIssueCardDoorResult ToIssueCardDoorResult(DoorOperationIssue detail, string? content = null)
        {
            return new KrIssueCardDoorResult
            {
                Success = detail.Success,
                RequestXML = string.IsNullOrEmpty(content) ? detail.RequestContent : content,
                ResponseXML = detail.ResponseContent,
                ErrorMessage = detail.ErrorMessage,
            };
        }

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

        private static string BuildDoorErrorMsg(
            DoorOperationIssue? timeDetail, IReadOnlyList<HolidayGroupOperationIssue>? holidayDetails)
        {
            var messages = new List<string>();
            timeDetail ??= new DoorOperationIssue();

            if (!timeDetail.Success)
            {
                messages.Add($"周计划下发失败：{timeDetail.ErrorMessage}");
            }

            if (holidayDetails != null)
            {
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
            }

            return string.Join("；", messages);
        }

        private sealed class TimePeriodIssueRequest
        {
            public string CfgCmd { get; set; } = string.Empty;
            public int GroupID { get; set; }
            public List<TimePeriodIssueItem>? TimePeriods { get; set; }
        }

        private sealed class TimePeriodIssueItem
        {
            public int Week { get; set; }
            public string WeekName { get; set; } = string.Empty;
            public int Index { get; set; }
            public bool Enable { get; set; }
            public string Begin { get; set; } = string.Empty;
            public string End { get; set; } = string.Empty;
        }

        /// <inheritdoc />
        public async Task ReportLeavesAsync(
            string machineSn, bool reset, IReadOnlyList<LeaveSyncResult> results, CancellationToken ct)
        {
            if (results.Count == 0)
            {
                return;
            }

            if (results[0].AuthRuleProfile)
            {
                var setData = new List<KrPutSyncLeaveData>();
                foreach (var r in results.Where(x => x.Success))
                {
                    if (!Guid.TryParse(r.PlatformKey, out var id))
                    {
                        continue;
                    }

                    setData.Add(new KrPutSyncLeaveData
                    {
                        ErrorMessage = string.Empty,
                        ErrorNumber = 0,
                        ErrorTime = null,
                        Id = id,
                        State = 3,
                    });
                }

                if (setData.Count > 0)
                {
                    string url = _api.GetUrl(_options.AuthRuleUpdateLeaveUrl, machineSn);
                    await _api.PutAsync(url, setData, ct);
                }
            }
            else
            {
                var succeedIds = new List<Guid>();
                foreach (var r in results.Where(x => x.Success))
                {
                    if (Guid.TryParse(r.PlatformKey, out var id))
                    {
                        succeedIds.Add(id);
                    }
                }

                if (succeedIds.Count > 0)
                {
                    string url = _api.GetUrl(reset ? _options.UpdateReset : _options.UpdateLeave, machineSn);
                    await _api.PutAsync(url, succeedIds, ct);
                }
            }
        }

        /// <inheritdoc />
        public async Task ReportAcsEventAsync(
            string machineSn, AcsEventQuery query, string dataJson, bool hasRecords, CancellationToken ct)
        {
            var payload = new KrSetAcsEvent
            {
                Data = dataJson,
                State = hasRecords ? 3 : 2,
                Id = query.Id,
            };

            string response = await _api.PutAsync(_options.SyncAcsEventUrl, payload, ct);
            LogHelper.Error(response);
        }

        #endregion

        #region 队列模式整批回执

        /// <inheritdoc />
        public async Task SendReceiptAsync(PlatformReceiptContext context, CancellationToken ct)
        {
            if (!Enum.TryParse<PlatformSyncChannel>(context.Channel, ignoreCase: true, out var parsed))
            {
                _logger.LogWarning(
                    "设备 {DeviceSn} 的回执通道 {Channel} 无法识别，已跳过", context.MachineSn, context.Channel);
                return;
            }

            switch (parsed)
            {
                case PlatformSyncChannel.PersonNormal:
                    await SendPersonNormalReceiptAsync(context, ct);
                    break;
                case PlatformSyncChannel.PersonAuthRule:
                    await SendAuthPersonReceiptAsync(context, ct);
                    break;
                case PlatformSyncChannel.DoorNormal:
                    await SendDoorNormalReceiptAsync(context, ct);
                    break;
                case PlatformSyncChannel.DoorAuthRule:
                    await SendAuthDoorReceiptAsync(context, ct);
                    break;
                case PlatformSyncChannel.LeaveNormalSync:
                    await SendNormalLeaveReceiptAsync(context, reset: false, ct);
                    break;
                case PlatformSyncChannel.LeaveNormalReset:
                    await SendNormalLeaveReceiptAsync(context, reset: true, ct);
                    break;
                case PlatformSyncChannel.LeaveAuthRule:
                    await SendAuthLeaveReceiptAsync(context, ct);
                    break;
            }
        }

        private async Task SendPersonNormalReceiptAsync(PlatformReceiptContext context, CancellationToken ct)
        {
            var items = context.Items;
            int returnDataType = items.FirstOrDefault()?.ReturnDataType ?? 0;

            var successIds = items
                .Where(i => i.Success && i.DataId != null)
                .Select(i => i.DataId!.Value)
                .Distinct()
                .ToList();

            if (successIds.Count > 0)
            {
                string url = _api.GetReturnUrl(
                    _options.ReturnDataUrl, context.MachineSn, string.Join(",", successIds), returnDataType);
                await _api.PutAsync(url, null, ct);
            }

            var failures = items
                .Where(i => !i.Success)
                .Select(i => new KrReturnErrorModel
                {
                    DataId = i.DataId ?? 0,
                    Err = i.ErrorMessage ?? "设备下发失败",
                    ErrCode = 0,
                })
                .ToList();

            if (failures.Count > 0)
            {
                string url = _api.GetReturnUrl(_options.ReturnErrorUrl, context.MachineSn, null, returnDataType);
                await _api.PutAsync(url, failures, ct);
            }
        }

        private async Task SendAuthPersonReceiptAsync(PlatformReceiptContext context, CancellationToken ct)
        {
            var putList = new List<KrPutSyncPersonData>();

            foreach (var item in context.Items)
            {
                bool ok = item.Success;
                var detail = item.PersonDetail;

                putList.Add(new KrPutSyncPersonData
                {
                    Id = item.PlatformId,
                    State = ok ? 3 : 2,
                    ErrorMessage = ok ? string.Empty : (item.ErrorMessage ?? "设备下发失败"),
                    IssuePersonInfoResult = detail?.InfoResult != null
                        ? new KrIssuePersonInfoResult
                        {
                            Success = detail.InfoResult.Success,
                            ErrorMessage = detail.InfoResult.ErrorMessage,
                        }
                        : new KrIssuePersonInfoResult { Success = ok },
                    IssuePersonCardResult = detail?.CardResult == null
                        ? null
                        : new KrIssuePersonCardResult
                        {
                            Success = detail.CardResult.Success,
                            ErrorMessage = detail.CardResult.ErrorMessage,
                        },
                    IssuePersonFaceResult = detail?.FaceResult == null
                        ? null
                        : new KrIssuePersonFaceResult
                        {
                            Success = detail.FaceResult.Success,
                            ErrorMessage = detail.FaceResult.ErrorMessage,
                        },
                    SourceId_List = item.SourceIdList,
                    SourceId_List1 = item.SourceIdList1,
                });
            }

            if (putList.Count > 0)
            {
                await _api.PutAsync(_options.SyncPersonData, putList, ct);
            }
        }

        private async Task SendDoorNormalReceiptAsync(PlatformReceiptContext context, CancellationToken ct)
        {
            var successIds = new List<int>();
            var failures = new List<KrErrInfo>();

            foreach (var item in context.Items)
            {
                int dataId = item.DataId ?? 0;
                if (item.Success)
                {
                    successIds.Add(dataId);
                }
                else
                {
                    failures.Add(new KrErrInfo { DataId = dataId, Err = item.ErrorMessage ?? "设备下发失败" });
                }
            }

            var report = new KrPutDoorUpdateData
            {
                SuccessDataIds = successIds,
                FailureData = failures,
            };

            await _api.PutAsync(_options.DoorUpdateDataUrl, report, ct);
        }

        private async Task SendAuthDoorReceiptAsync(PlatformReceiptContext context, CancellationToken ct)
        {
            var list = new List<KrPutSyncDoorData>();

            foreach (var item in context.Items)
            {
                bool ok = item.Success;
                list.Add(new KrPutSyncDoorData
                {
                    Id = item.PlatformId ?? Guid.Empty,
                    State = ok ? 3 : 2,
                    ErrorNumber = ok ? 1 : 0,
                    ErrorMessage = ok ? string.Empty : (item.ErrorMessage ?? "设备下发失败"),
                    ErrorTime = ok ? null : (item.FinishedAt ?? DateTime.Now),
                });
            }

            if (list.Count > 0)
            {
                string url = _api.GetUrl(_options.SyncDoorData, context.MachineSn);
                await _api.PutAsync(url, list, ct);
            }
        }

        private async Task SendNormalLeaveReceiptAsync(
            PlatformReceiptContext context, bool reset, CancellationToken ct)
        {
            var ids = context.Items
                .Where(i => i.Success && i.PlatformId is { } id && id != Guid.Empty)
                .Select(i => i.PlatformId!.Value)
                .Distinct()
                .ToList();

            if (ids.Count == 0)
            {
                return;
            }

            string url = _api.GetUrl(reset ? _options.UpdateReset : _options.UpdateLeave, context.MachineSn);
            await _api.PutAsync(url, ids, ct);
        }

        private async Task SendAuthLeaveReceiptAsync(PlatformReceiptContext context, CancellationToken ct)
        {
            var list = new List<KrPutSyncLeaveData>();

            foreach (var item in context.Items)
            {
                bool ok = item.Success;
                list.Add(new KrPutSyncLeaveData
                {
                    Id = item.PlatformId,
                    State = ok ? 3 : 2,
                    ErrorMessage = ok ? string.Empty : (item.ErrorMessage ?? "设备下发失败"),
                    ErrorNumber = ok ? 0 : 1,
                    ErrorTime = ok ? null : (item.FinishedAt ?? DateTime.Now),
                });
            }

            if (list.Count > 0)
            {
                string url = _api.GetUrl(_options.AuthRuleUpdateLeaveUrl, context.MachineSn);
                await _api.PutAsync(url, list, ct);
            }
        }

        #endregion

        #region 远程服务配置上报

        /// <inheritdoc />
        public async Task PushRemoteServiceConfigAsync(string machineSn, CancellationToken ct)
        {
            string url = _options.RemoteServiceConfigUrl.Trim();
            var payload = new RemoteServiceConfigPushRequest
            {
                RemoteServiceConfigId = _options.RemoteServiceConfigId ?? string.Empty,
                DeviceId = machineSn,
            };

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));

            string body = await _api.PostAsync(url, payload, maxRetryAttempts: 1, cancellationToken: timeout.Token);
            _logger.LogInformation(
                "远程服务配置上报：设备 {DeviceSn} 成功，响应：{Body}", machineSn, Truncate(body));
        }

        private static string Truncate(string? body)
        {
            if (string.IsNullOrEmpty(body))
            {
                return "(空)";
            }

            return body.Length <= 300 ? body : body[..300] + "…";
        }

        #endregion
    }
}
