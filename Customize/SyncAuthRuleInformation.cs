using DaHuaMachineDocking.Distribute;
using DahuaMachineDocking.WebApi.Services.PlatformSync;
using ISUPSDK.NETCore.Model;
using System.Web;

namespace DaHuaMachineDocking.Customize
{
    public static class SyncAuthRuleInformation
    {

        public static async Task SyncDevicesAsync(im_machine machine, Settings settings)
        {
            string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
            var url = Common.GetUrl(settings.PutInfoData, machine.MachineSN, 1);
            string urlDB = await PlatformApiClient.GetAsync(url, authorizationToken);
            if (!string.IsNullOrWhiteSpace(urlDB))
            {
                var UpdateSetting = JsonHepler.FromJson<UpdateData<SyncData>>(urlDB);
                if (UpdateSetting == null)
                {
                    return;
                }

                if (UpdateSetting.Status && UpdateSetting.Data != null)
                {
                    bool NeedInit = UpdateSetting.Data.NeedInit;

                    if (NeedInit)
                    {
                        if (!await AllInit(machine, settings)) // 异步调用 AllInit
                            return;
                    }

                    if (UpdateSetting.Data.DoorCount > 0 && !NeedInit)
                    {
                        await SyncDoorData(machine, settings);
                    }
                    if (UpdateSetting.Data.AuthRulePersonData > 0 && !NeedInit)
                    {
                       await SetPersonAsync(machine, settings);
                    }

                    await SetAcsEvent(machine, settings);

                    if (UpdateSetting.Data.LeaveResetSyncCount > 0 && !NeedInit)
                    {
                       await SetLeaveResetSyncAsync(machine, settings);
                    }

                    if (UpdateSetting.Data.LeaveSyncCount > 0 && !NeedInit)
                    {
                       await SetLeaveSyncAsync(machine, settings);
                    }

                }

            }
        }



        /// <summary>
        /// 全部初始化
        /// </summary>
        private static async Task<bool> AllInit(im_machine machine, Settings settings)
        {
            try
            {
                bool ret1 = SetPersonCard.Clear(machine.lLoginID);
                bool ret2 = SetPersonInfo.Clear(machine.lLoginID, 5000);
                bool ret3 = SetPersonInfo.PostManager(machine.lLoginID, machine.adminId, machine.adminName, machine.adminPwd);
                bool ret4 = SetPersonFace.Clear(machine.lLoginID);
                if (!(ret1 && ret2 && ret3 && ret4))
                    return false;
                //设置DoorOpenMethod(开门方式):

                bool lb = false;
                string name = "";
                for (int i = 1; i < 16; i++)
                {

                    name = "门" + i;

                    var doorData = new DoorData() { groupID = i, fromTime1 = "00:00:00", toTime1 = "00:00:10", name = name };


                    lb = SetDoor.SetTime(machine.lLoginID, doorData);

                    LogHelper.Info("设置门" + i + "时间；是否成功" + lb);
                }

                #region 全天候不通行模板

                var doorData1 = new DoorData { groupID = 99, fromTime1 = "00:00:00", toTime1 = "00:00:03", name = "全天候不通行模板" };
                lb = SetDoor.SetTime(machine.lLoginID, doorData1);


                LogHelper.Info("设置门全天候不通行模板时间；是否成功" + lb);
                #endregion

                #region 全天候通行模板 

                var doorData2 = new DoorData { groupID = 98, fromTime1 = "00:00:00", toTime1 = "23:59:59", name = "全天候通行模板" };
                lb = SetDoor.SetTime(machine.lLoginID, doorData2);

                LogHelper.Info("设置门全天候通行模板时间；是否成功" + lb);
                #endregion


                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                var url = Common.GetUrl(settings.ReturnInitUrl, machine.MachineSN);
                string urlDB = await PlatformApiClient.PutAsync(url, null, authorizationToken); // 异步调用 PostUrl


                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error("全部初始化：", ex);
                return false;
            }
        }



        /// <summary>
        /// 设置请假同步数据
        /// </summary>
        /// <param name="machine"></param>
        /// <param name="settings"></param>
        /// <returns></returns>
        public static async Task SetLeaveSyncAsync(im_machine machine, Settings settings)
        {
            try
            {
                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                var url = Common.GetUrl(settings.AuthRuleLeaveSyncDatasUrl, machine.MachineSN, settings.RecordNumber); //每次下发条数
                var urlDB = await PlatformApiClient.GetAsync(url, authorizationToken); // 异步调用 PostUrl
                if (!string.IsNullOrWhiteSpace(urlDB))
                {
                    var UpdateSetting = JsonHepler.FromJson<UpdateData<List<LeaveSyncData>>>(urlDB);
                    if (UpdateSetting == null)
                    {
                        return;
                    }

                    // 队列模式：请假先入队，设备下发成功后再由回执任务回传
                    if (PlatformSyncQueueProvider.Enabled && PlatformSyncQueueProvider.Current is { } queue)
                    {
                        await EnqueueAuthLeaveSyncBatchAsync(queue, machine, UpdateSetting.Data, settings);
                        return;
                    }

                    var succeedIds = new List<Guid>();
                    List<PutSyncLeaveData> setData = [];
                    foreach (var item in UpdateSetting.Data)
                    {
                        Person person = new()
                        {
                            PersonId = item.PersonId,
                            PlanTemplateNo = item.DoorCode.ToString(),
                            BeginTime = item.BeginTime,
                            EndTime = item.EndTime,
                            PersonType = item.PersonType,
                            ValidEnable = true,
                            HolidayGroupCode = item.HolidayGroupCode,
                            PersonName = item.PersonName,
                        };
                        string type = "";
                        switch (item.PersonType)
                        {
                            case "01":
                                type = "10";
                                break;
                            case "02":
                                type = "20";
                                break;
                            case "03":
                                type = "30";
                                break;


                            default:
                                break;
                        }
                        string szUserId = type + item.PersonId.ToString() + "-" + machine.MachineSN;


                        var da = SetPersonInfo.Set(machine.lLoginID, person, szUserId);
                        if (da.lb)
                        {
                            setData.Add(new PutSyncLeaveData()
                            {
                                ErrorMessage = "",
                                ErrorNumber = 0,
                                ErrorTime = null,
                                Id = item.Id,
                                State = 3

                            });
                        }

                       
                    }
                   
                    if (setData.Count > 0)
                    {
                        authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                        url = Common.GetUrl(settings.AuthRuleUpdateLeaveUrl, machine.MachineSN); //每次下发条数
                        urlDB = await PlatformApiClient.PutAsync(url, setData, authorizationToken); // 异步调用 PostUrl


                    }


                }
            }
            catch (Exception ex)
            {

                LogHelper.Error($"MachineSN：{machine.MachineSN}， 设置请假同步数据：", ex);
            }
        }



        /// <summary>
        /// 设置请假恢复数据
        /// </summary>
        /// <param name="machine"></param>
        /// <param name="settings"></param>
        /// <returns></returns>
        public static async Task SetLeaveResetSyncAsync(im_machine machine, Settings settings)
        {
            try
            {
                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                var url = Common.GetUrl(settings.AuthRuleLeaveResetSyncDatasUrl, machine.MachineSN, settings.RecordNumber); //每次下发条数
                var urlDB = await PlatformApiClient.GetAsync(url, authorizationToken); // 异步调用 PostUrl
                if (!string.IsNullOrWhiteSpace(urlDB))
                {
                    var UpdateSetting = JsonHepler.FromJson<UpdateData<List<LeaveResetSyncData>>>(urlDB);
                    if (UpdateSetting == null)
                    {
                        return;
                    }

                    // 队列模式：请假恢复先入队，设备下发成功后再由回执任务回传
                    if (PlatformSyncQueueProvider.Enabled && PlatformSyncQueueProvider.Current is { } queue)
                    {
                        await EnqueueAuthLeaveResetBatchAsync(queue, machine, UpdateSetting.Data, settings);
                        return;
                    }

                    var succeedIds = new List<Guid>();
                    List<PutSyncLeaveData> setData = [];
                    foreach (var item in UpdateSetting.Data)
                    {
                        Person person = new()
                        {
                            PersonId = item.PersonId,

                            BeginTime = "2017-08-01T17:30:08",
                            EndTime = "2030-08-01T17:30:08",
                            PersonType = item.PersonType,
                            ValidEnable = false,
                            PlanTemplateNo = item.DoorCode.ToString(),
                            PersonName = item.PersonName,
                            HolidayGroupCode = item.HolidayGroupCode,

                        };

                        string type = "";
                        switch (item.PersonType)
                        {
                            case "01":
                                type = "10";
                                break;
                            case "02":
                                type = "20";
                                break;
                            case "03":
                                type = "30";
                                break;


                            default:
                                break;
                        }

                        string szUserId = type + item.PersonId.ToString() + "-" + machine.MachineSN;
                        var da = SetPersonInfo.Set(machine.lLoginID, person, szUserId);
                        if (da.lb)
                        {
                            
                            setData.Add(new PutSyncLeaveData()
                            {
                                ErrorMessage = "",
                                ErrorNumber = 0,
                                ErrorTime = null,
                                Id = item.Id,
                                State = 3

                            });
                        }
                    }

                    if (setData.Count > 0)
                    {
                        authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                        url = Common.GetUrl(settings.AuthRuleUpdateLeaveUrl, machine.MachineSN); //每次下发条数
                        urlDB = await PlatformApiClient.PutAsync(url, setData, authorizationToken); // 异步调用 PostUrl
                    }


                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"MachineSN：{machine.MachineSN}， 设置请假恢复数据：", ex);

            }
        }


        private static async Task SetPersonAsync(im_machine machine, Settings settings)
        {
            try
            {
                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                var url = Common.GetUrl(settings.SyncPersonData, machine.MachineSN, settings.RecordNumber); //每次下发条数
                var urlDB = await PlatformApiClient.GetAsync(url, authorizationToken); // 异步调用 PostUrl

                if (!string.IsNullOrWhiteSpace(urlDB))
                {
                    var UpdateData = JsonHepler.FromJson<UpdateData<List<SyncPersonDataPage>>>(urlDB);

                    if (UpdateData != null && UpdateData.Status)
                    {
                        if (UpdateData.Data != null && UpdateData.Data.Count > 0)
                        {
                            // 队列模式：人员增 / 改 / 删先入队，设备下发与平台回执都交给后台任务
                            if (PlatformSyncQueueProvider.Enabled && PlatformSyncQueueProvider.Current is { } queue)
                            {
                                await EnqueueAuthPersonBatchAsync(queue, machine, UpdateData.Data, settings);
                                return;
                            }

                            List<PutSyncPersonData> putSyncPersonDatas = [];
                            


                            foreach (var item in UpdateData.Data)
                            {
                                int State = 1;
                                OperationMachineResult operationMachineResult = new();
                                string ErrorMessage = string.Empty;



                                switch (item.Method)
                                {

                                    case 1:
                                        operationMachineResult = await AddPersonAsync(machine, settings, item);
                                        State = operationMachineResult.Success ? 3 : 2;
                                        break;
                                    case 2:
                                        operationMachineResult = await AddPersonAsync(machine, settings, item);
                                        State = operationMachineResult.Success ? 3 : 2;
                                        break;
                                    case 3:
                                        var delPerson = DeletePerson(machine, item);
                                        State = delPerson.Item1 ? 3 : 2;
                                        ErrorMessage = delPerson.Item2;

                                        break;

                                    default:
                                        break;
                                }


                                putSyncPersonDatas.Add(new PutSyncPersonData()
                                {
                                    Id = item.Id,
                                    ErrorMessage = ErrorMessage,
                                    State = State,
                                    IssuePersonCardResult = operationMachineResult.IssuePersonCardResult,
                                    IssuePersonInfoResult = operationMachineResult.IssuePersonInfoResult,
                                    IssuePersonFaceResult = operationMachineResult.IssuePersonFaceResult,
                                    SourceId_List = item.SourceId_List,
                                    SourceId_List1 = item.SourceId_List1,

                                });
                            }



                            if (putSyncPersonDatas != null && putSyncPersonDatas.Count > 0)
                            {

                                authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1 ?? "");

                                await PlatformApiClient.PutAsync(settings.SyncPersonData, putSyncPersonDatas, authorizationToken);


                            }
                        }
                    }
                }

            }
            catch (Exception ex)
            {

                LogHelper.Error($"MachineSN：{machine.MachineSN}， SetPersonAsync：", ex);
            }
        }



        /// <summary>
        /// 删除用户
        /// </summary>
        /// <param name="machine"></param>
        /// <param name="person"></param>
        /// <returns></returns>
        public static (bool, string) DeletePerson(im_machine machine, SyncPersonDataPage person)
        {
            try
            {
                string type = "";
                switch (person.PersonType)
                {
                    case "01":
                        type = "10";
                        break;
                    case "02":
                        type = "20";
                        break;
                    case "03":
                        type = "30";
                        break;


                    default:
                        break;
                }


                string szuserId = type + person.PersonId.ToString() + "-" + machine.MachineSN;

                var da = SetPersonInfo.Del(machine.lLoginID, szuserId);


                if (da.lb)
                {
                    return (true,"");
                }

                return (false, "");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"MachineSN：{machine.MachineSN}， DeletePerson：", ex);
                return (false, "删除失败");
            }
        }



        /// <summary>
        /// 添加用户
        /// </summary>
        /// <param name="machine"></param>
        /// <param name="person"></param>
        /// <returns></returns>
        public static async Task<OperationMachineResult> AddPersonAsync(im_machine machine, Settings settings, SyncPersonDataPage person)
        {
            OperationMachineResult result = new();

            try
            {
                string type = "";
                switch (person.PersonType)
                {
                    case "01":
                        type = "10";
                        break;
                    case "02":
                        type = "20";
                        break;
                    case "03":
                        type = "30";
                        break;


                    default:
                        break;
                }


                string szuserId = type + person.PersonId.ToString() + "-" + machine.MachineSN;
               
                var ret1 = false;
                var personInfo = SetPersonInfo.Add(machine.lLoginID, person, szuserId);
                ret1 = personInfo.lb;
                result.IssuePersonInfoResult = new IssuePersonInfoResult()
                {
                    ErrorMessage = personInfo.erroStr,
                    Success = ret1
                };

                result.Success = ret1;
                //添加卡
                if (!string.IsNullOrEmpty(person.CardId) && ret1)
                {
                    var personCard = SetPersonCard.Add(machine.lLoginID, person.CardId, szuserId);
                    result.Success = personCard.lb;
                    result.IssuePersonCardResult = new IssuePersonCardResult()
                    {
                        Success = personCard.lb,
                        ErrorMessage = personCard.erroStr,

                    };
                }
                
                if (ret1 && !string.IsNullOrWhiteSpace(person.Pic))
                {
                    var per = await SetPersonFace.AddFaceAsync(machine.lLoginID, szuserId, person.Pic);
                    result.IssuePersonFaceResult = new IssuePersonFaceResult()
                    {
                        Success = per.Success,
                        ErrorMessage = per.ErrorMessage
                    };
                    result.Success = per.Success;
                }
                return result;

            }
            catch (Exception ex)
            {

                LogHelper.Error($"MachineSN：{machine.MachineSN}， AddPersonAsync：", ex);

                return result;
            }
        }



        /// <summary>
        /// 更新门禁信息
        /// </summary>
        /// <param name="machine">门禁设备实体</param>
        /// <param name="settings">系统配置</param>
        private static async Task SyncDoorData(im_machine machine, Settings settings)
        {
           


            try
            {
                var authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1 ?? string.Empty);
                var requestUrl = Common.GetUrl(settings.SyncDoorData, machine.MachineSN, 15);
                var currentTime = DateTime.Now;

                string doorDataResponse = await PlatformApiClient.GetAsync(requestUrl, authorizationToken);

                if (string.IsNullOrWhiteSpace(doorDataResponse))
                {
                    //Common.WriteFileHours("SyncDoorData.txt", true, $"设备{machine.MachineSN}未获取到门禁同步数据");
                    return;
                }
                var updateSetting = JsonHepler.FromJson<UpdateData<List<AuthRuleDoorData>>>(doorDataResponse);
                if (updateSetting == null || !updateSetting.Status || updateSetting.Data == null || updateSetting.Data.Count == 0)
                {
                   // Common.WriteFileHours("SyncDoorData.txt", true, $"设备{machine.MachineSN}同步数据无效：Status={updateSetting?.Status}, 数据量={updateSetting?.Data?.Count ?? 0}");
                    return;
                }

                // 队列模式：门禁操作先入队，入队失败 / 类型不支持的项立即回传失败
                if (PlatformSyncQueueProvider.Enabled && PlatformSyncQueueProvider.Current is { } queue)
                {
                    await EnqueueAuthDoorBatchAsync(queue, machine, updateSetting.Data, settings);
                    return;
                }

                var syncResultList = new List<PutSyncDoorData>();


                foreach (var doorItem in updateSetting.Data)
                {
                    try
                    {
                        switch (doorItem.Method)
                        {
                            // 新增/更新门禁（原Method=1/2）
                            case 1:
                            case 2:
                                HandleAddOrUpdateDoor(machine, doorItem, currentTime, syncResultList);
                                break;

                            // 删除门禁（原Method=3）
                            case 3:
                                HandleDeleteDoor(machine, doorItem, currentTime, syncResultList);
                                break;

                            // 未知操作类型
                            default:
                                syncResultList.Add(CreateSyncResult(doorItem.Id, 1,
                                    $"不支持的操作类型：Method={doorItem.Method}", currentTime, 2));

                                LogHelper.Error($"设备{machine.MachineSN}门禁项{doorItem.Id}操作类型无效：{doorItem.Method}");
                                break;
                        }
                    }
                    catch (Exception itemEx)
                    {


                        var errorMsg = $"门禁项{doorItem.Id}处理异常";

                        LogHelper.Error(errorMsg, itemEx);
                        syncResultList.Add(CreateSyncResult(doorItem.Id, 1, errorMsg, currentTime,2));
                    }
                }



                if (syncResultList.Any())
                {

                    authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1 ?? string.Empty);
                    requestUrl = Common.GetUrl(settings.SyncDoorData, machine.MachineSN);
                    await PlatformApiClient.PutAsync(requestUrl, syncResultList, authorizationToken);
                }

            }
            catch (Exception ex)
            {
                var errorMsg = $"设备{machine?.MachineSN ?? "未知"}同步门禁数据全局异常";

                LogHelper.Error(errorMsg, ex);
            }
        }
        #region 私有辅助方法

        #region 队列模式（入队辅助）

        /// <summary>
        /// 队列模式：认证规则人员增 / 改 / 删入队。
        /// 入队失败的项立即按 <c>State=2</c> 回传（平台可重试），成功的项由
        /// <c>Customize/PlatformReceiptJob</c> 在整批下发结束后统一回传。
        /// </summary>
        private static async Task EnqueueAuthPersonBatchAsync(
            PlatformSyncQueue queue,
            im_machine machine,
            List<SyncPersonDataPage>? data,
            Settings settings)
        {
            if (data == null || data.Count == 0)
            {
                return;
            }

            string batchId = PlatformSyncQueue.NewBatchId();
            List<PutSyncPersonData> failures = [];

            foreach (var item in data)
            {
                // 与原直发逻辑一致：只处理新增(1) / 修改(2) / 删除(3)，其它类型直接跳过（不入队也不回传）
                if (item.Method is not (1 or 2 or 3))
                {
                    LogHelper.Warn($"设备{machine.MachineSN} 认证规则人员操作类型无效（Method={item.Method}），已跳过");
                    continue;
                }

                if (await queue.TryEnqueueAuthPersonAsync(machine, item, batchId))
                {
                    continue;
                }

                failures.Add(new PutSyncPersonData
                {
                    Id = item.Id,
                    State = 2,
                    ErrorMessage = "加入下发队列失败",
                    SourceId_List = item.SourceId_List,
                    SourceId_List1 = item.SourceId_List1,
                });
            }

            if (failures.Count > 0)
            {
                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1 ?? string.Empty);
                await PlatformApiClient.PutAsync(settings.SyncPersonData, failures, authorizationToken);
            }
        }

        /// <summary>队列模式：认证规则门禁入队；入队失败 / 类型不支持的项立即回传失败。</summary>
        private static async Task EnqueueAuthDoorBatchAsync(
            PlatformSyncQueue queue,
            im_machine machine,
            List<AuthRuleDoorData>? data,
            Settings settings)
        {
            if (data == null || data.Count == 0)
            {
                return;
            }

            string batchId = PlatformSyncQueue.NewBatchId();
            var currentTime = DateTime.Now;
            var syncResultList = new List<PutSyncDoorData>();

            foreach (var doorItem in data)
            {
                if (doorItem.Method is not (1 or 2 or 3))
                {
                    syncResultList.Add(CreateSyncResult(doorItem.Id, 1,
                        $"不支持的操作类型：Method={doorItem.Method}", currentTime, 2));
                    continue;
                }

                if (!await queue.TryEnqueueAuthDoorAsync(machine, doorItem, batchId))
                {
                    syncResultList.Add(CreateSyncResult(doorItem.Id, 1, "加入下发队列失败", currentTime, 2));
                }
            }

            if (syncResultList.Count > 0)
            {
                var authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1 ?? string.Empty);
                var requestUrl = Common.GetUrl(settings.SyncDoorData, machine.MachineSN);
                await PlatformApiClient.PutAsync(requestUrl, syncResultList, authorizationToken);
            }
        }

        /// <summary>队列模式：认证规则请假入队。</summary>
        private static async Task EnqueueAuthLeaveSyncBatchAsync(
            PlatformSyncQueue queue,
            im_machine machine,
            List<LeaveSyncData>? data,
            Settings settings)
        {
            if (data == null || data.Count == 0)
            {
                return;
            }

            string batchId = PlatformSyncQueue.NewBatchId();

            foreach (var item in data)
            {
                var person = new Person
                {
                    PersonId = item.PersonId,
                    PlanTemplateNo = item.DoorCode.ToString(),
                    BeginTime = item.BeginTime,
                    EndTime = item.EndTime,
                    PersonType = item.PersonType,
                    ValidEnable = true,
                    HolidayGroupCode = item.HolidayGroupCode,
                    PersonName = item.PersonName,
                };

                string userId = BuildUserId(item.PersonType, item.PersonId, machine.MachineSN);

                if (!await queue.TryEnqueueLeaveAsync(machine, person, userId, authRule: true, reset: false, item.Id, batchId))
                {
                    LogHelper.Warn($"设备{machine.MachineSN} 认证规则请假入队失败：{userId}（平台数据 {item.Id}）");
                }
            }
        }

        /// <summary>队列模式：认证规则请假恢复入队。</summary>
        private static async Task EnqueueAuthLeaveResetBatchAsync(
            PlatformSyncQueue queue,
            im_machine machine,
            List<LeaveResetSyncData>? data,
            Settings settings)
        {
            if (data == null || data.Count == 0)
            {
                return;
            }

            string batchId = PlatformSyncQueue.NewBatchId();

            foreach (var item in data)
            {
                var person = new Person
                {
                    PersonId = item.PersonId,
                    BeginTime = "2017-08-01T17:30:08",
                    EndTime = "2030-08-01T17:30:08",
                    PersonType = item.PersonType,
                    ValidEnable = false,
                    PlanTemplateNo = item.DoorCode.ToString(),
                    PersonName = item.PersonName,
                    HolidayGroupCode = item.HolidayGroupCode,
                };

                string userId = BuildUserId(item.PersonType, item.PersonId, machine.MachineSN);

                if (!await queue.TryEnqueueLeaveAsync(machine, person, userId, authRule: true, reset: true, item.Id, batchId))
                {
                    LogHelper.Warn($"设备{machine.MachineSN} 认证规则请假恢复入队失败：{userId}（平台数据 {item.Id}）");
                }
            }
        }

        /// <summary>平台人员类型 → 设备侧用户 ID（<c>{type}{personId}-{machineSn}</c>）。</summary>
        private static string BuildUserId(string? personType, int personId, string machineSn)
        {
            string type = personType switch
            {
                "01" => "10",
                "02" => "20",
                "03" => "30",
                _ => string.Empty,
            };

            return $"{type}{personId}-{machineSn}";
        }

        #endregion

        /// <summary>
        /// 创建同步结果对象
        /// </summary>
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



        /// <summary>
        /// 处理门禁新增/更新逻辑
        /// </summary>
        /// <summary>
        /// 处理新增/更新门禁（认证规则；供队列模式执行器复用，设备报文与直发模式一致）。
        /// </summary>
        public static void HandleAddOrUpdateDoor(im_machine machine,
            AuthRuleDoorData doorItem,
            DateTime currentTime,
            List<PutSyncDoorData> syncResultList)
        {
         

            OperationDoorResult operationDoorResult = new();

            // 构建门禁数据
            var doorData = new DoorData
            {
                groupID = doorItem.Code,

                method = doorItem.Method,
                TimePeriods = doorItem.TimePeriods,
                HolidayGroupDatas = doorItem.HolidayGroupDatas,
                name = doorItem.Name,


            };

            // 周计划（模板 + 时间段）一次下发，下发明细用于回填模板结果与时间段结果
            var ret = SetDoor.SetTime(machine.lLoginID, doorData, out DoorIssueDetail timeDetail);

            // 参考 HolidaySetForm：下发假日组（SPECIALDAY_GROUP）+ 假日计划（SPECIALDAYS_SCHEDULE）
            // 假日计划生效门通道号按现有 Code 字段推导
            var holidayRet = SetDoor.SetHoliday(machine.lLoginID, doorItem.HolidayGroupDatas, doorItem.Code,
                out List<HolidayIssueDetail> holidayDetails);

            operationDoorResult.Success = ret && holidayRet;
            operationDoorResult.IssueCardTemplateResult = ToIssueCardDoorResult(timeDetail);
            operationDoorResult.IssueTimePeriodResult =
                ToIssueCardDoorResult(timeDetail, BuildTimePeriodResult(timeDetail.PlainContent));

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

            string operationDoorResult_str = string.Empty;
            operationDoorResult_str = JsonHepler.ToJson(operationDoorResult);
            syncResultList.Add(new PutSyncDoorData()
            {
                Id = doorItem.Id,
                State = operationDoorResult.Success ? 3 : 2,
                ErrorMessage = operationDoorResult.Success ? string.Empty : BuildDoorErrorMsg(timeDetail, holidayDetails),
                ErrorNumber = operationDoorResult.Success ? 1 : 0,
                ErrorTime = operationDoorResult.Success ? null : currentTime,
                OperationDoorResult = HttpUtility.UrlEncode(operationDoorResult_str),

            });
        }

        /// <summary>
        /// 下发明细转换为门禁下发结果（请求/响应内容取本次下发的设备配置内容与设备返回信息，字段名沿用原模型）
        /// </summary>
        /// <param name="detail">下发结果明细</param>
        /// <param name="content">回填到请求字段的内容；为空时取明细中的下发内容</param>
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

        /// <summary>
        /// 「周计划时间点结果」的请求内容：只列时间段，每条带「星期几 + 时段号」，
        /// 与 <see cref="IssueCardTemplateResult"/>（模板 + 星期分组结构）区分开。
        /// </summary>
        /// <param name="timePeriodContent">周计划下发明细里的时间点内容</param>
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

        /// <summary>
        /// 汇总周计划与假日计划的下发失败原因
        /// </summary>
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


        /// <summary>
        /// 周计划时间点下发内容的反序列化模型（与 SetDoor.BuildTimePeriodRequest 输出一致）
        /// </summary>
        private class TimePeriodIssueRequest
        {
            /// <summary>配置命令</summary>
            public string CfgCmd { get; set; } = string.Empty;

            /// <summary>周计划通道号（模板编号）</summary>
            public int GroupID { get; set; }

            /// <summary>时间点集合</summary>
            public List<TimePeriodIssueItem>? TimePeriods { get; set; }
        }

        /// <summary>
        /// 单个周计划时间点：星期几 + 时段号 + 起止时间
        /// </summary>
        private class TimePeriodIssueItem
        {
            /// <summary>星期（0=星期一 … 5=星期六，6=星期天，与 TimePeriod.Week 一致）</summary>
            public int Week { get; set; }

            /// <summary>星期名称</summary>
            public string WeekName { get; set; } = string.Empty;

            /// <summary>当天的第几个时间段（1-4）</summary>
            public int Index { get; set; }

            /// <summary>该时间点是否启用</summary>
            public bool Enable { get; set; }

            /// <summary>开始时间（HH:mm）</summary>
            public string Begin { get; set; } = string.Empty;

            /// <summary>结束时间（HH:mm）</summary>
            public string End { get; set; } = string.Empty;
        }

        #endregion



        /// <summary>
        /// 处理门禁删除逻辑
        /// </summary>
        public static void HandleDeleteDoor(im_machine machine, AuthRuleDoorData doorItem, DateTime currentTime, List<PutSyncDoorData> syncResultList)
        {

            const string DefaultTimeFrom = "00:00:00";
            const string DefaultTimeTo = "00:01:00";
            const string ErrorMsgTemplateTime = "设置计划模板或者设置计划时间失败";
            var doorData = new DoorData
            {
                fromTime1 = DefaultTimeFrom,
                toTime1 = DefaultTimeTo,
                fromTime2 = string.Empty,
                toTime2 = string.Empty,
                fromTime3 = string.Empty,
                toTime3 = string.Empty,
                fromTime4 = string.Empty,
                toTime4 = string.Empty
            };
            if (SetDoor.SetTime(machine.lLoginID, doorData))
            {
                syncResultList.Add(CreateSyncResult(doorItem.Id, 1,
                     string.Empty, null, 3));
            }
            else
            {
                syncResultList.Add(CreateSyncResult(doorItem.Id,1, ErrorMsgTemplateTime,
                   currentTime, 2));
            }
            
        }

        private static async Task SetAcsEvent(im_machine machine, Settings settings)
        {
            try
            {
                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                var url = Common.GetUrl(settings.SyncAcsEventUrl, machine.MachineSN);
                var urlDB = await PlatformApiClient.GetAsync(url, authorizationToken);

                if (!string.IsNullOrWhiteSpace(urlDB))
                {
                    var UpdateSetting = JsonHepler.FromJson<UpdateData<GetAcsEventModel>>(urlDB);

                    if (UpdateSetting == null)
                    {
                        return;
                    }

                    if (UpdateSetting.Status && UpdateSetting.Data != null)
                    {
                        var syncAcsEventResult = UpdateSetting.Data;

                        var endTime = syncAcsEventResult.EndTime;

                        var startTime = syncAcsEventResult.StartTime;


                        var da = QueryDoorRecord.Query(machine.lLoginID, startTime, endTime, settings.PicturePath, settings.PictureUrl);
                        string json_data = string.Empty;
                        int int_state = 1;
                        if (da != null && da.Count > 0)
                        {
                            json_data = JsonHepler.ToJson(da);
                            int_state = 3;
                        }
                        else
                        {
                            int_state = 2;
                        }

                        SetAcsEvent s = new()
                        {

                            Data = json_data,
                            State = int_state,
                            Id = syncAcsEventResult.Id,
                        };

                        authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                        string q = await PlatformApiClient.PutAsync(settings.SyncAcsEventUrl, s, authorizationToken);
                        LogHelper.Error(q);

                    }

                }


            }
            catch (Exception)
            {


            }
        }
    }
}
