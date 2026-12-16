using DaHuaMachineDocking.Distribute;
using DaHuaMachineDocking.Model;
using DahuaMachineDocking.WebApi.Services.PlatformSync;
using ISUPSDK.NETCore.Model;
using NetSDKCS;

namespace DaHuaMachineDocking.Customize
{
    public static class SyncInformation
    {
        #region 人员下发



        /// <summary>
        /// 删除用户
        /// </summary>
        /// <param name="machine"></param>
        /// <param name="Prefix"></param>
        /// <param name="person"></param>
        /// <param name="tempIdList"></param>
        /// <returns></returns>
        public static bool DeletePerson(im_machine machine, string Prefix, PersonData person, ref List<returnErrorModel> tempIdList)
        {
            try
            {

                string szuserId = Prefix + person.PersonId.ToString() + "-" + machine.MachineSN;

                var da=  SetPersonInfo.Del(machine.lLoginID, szuserId);


                if (da.lb)
                {
                    return true;
                }

                tempIdList.Add(new returnErrorModel()
                {
                    DataId = person.DataId,
                    Err = da.erroStr,
                    ErrCode = 0,
                });
                return false;

            }
            catch (Exception ex)
            {

                LogHelper.Error($"machineSn：{machine.MachineSN}；删除人员: {Prefix+ person.PersonId}",ex );
                return false;
            }
        }



        

        /// <summary>
        /// 添加人员基本信息（不含卡与人脸）。
        /// 卡走 /api/v1/card/issue，人脸走 /api/v1/face/issue。
        /// </summary>
        public static (bool lb, List<returnErrorModel> tempIdList) AddPersonInfo(im_machine machine, string Prefix, PersonData person)
        {
            var tempIdList = new List<returnErrorModel>();

            try
            {
                string szuserId = Prefix + person.PersonId.ToString() + "-" + machine.MachineSN;

                var result = SetPersonInfo.Add(machine.lLoginID, person, szuserId);
                if (result.lb)
                {
                    tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                }
                else
                {
                    tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = result.erroStr });
                }

                return (result.lb, tempIdList);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"machineSn：{machine.MachineSN}；添加人员: {Prefix + person.PersonId}", ex);
                return (false, tempIdList);
            }
        }

        /// <summary>
        /// 修改人员门权限（门序号 / 开门时段 / 假日计划 / 首卡权限）。
        /// 未传姓名时先读设备上的现有姓名，避免 INSERT 覆盖后姓名丢失。
        /// </summary>
        public static (bool lb, string erroStr) SetPersonPermission(im_machine machine, string Prefix, PersonPermission permission)
        {
            try
            {
                string szuserId = Prefix + permission.PersonId.ToString() + "-" + machine.MachineSN;

                if (string.IsNullOrWhiteSpace(permission.Name))
                {
                    var existing = QueryAccessInfo.QueryPerson(machine.lLoginID, szuserId, machine.MachineSN, Prefix, permission.PersonId);
                    if (existing.Exists)
                    {
                        permission.Name = existing.Name;
                    }
                }

                return SetPersonInfo.SetPermission(machine.lLoginID, permission, szuserId);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"machineSn：{machine.MachineSN}；修改门权限: {Prefix + permission.PersonId}", ex);
                return (false, ex.Message);
            }
        }

        /// <summary>
        /// 添加用户
        /// </summary>
        /// <param name="machine"></param>
        /// <param name="Prefix"></param>
        /// <param name="person"></param>
        /// <returns></returns>
        public static async Task<(bool lb, List<returnErrorModel> tempIdList)> AddPerson(im_machine machine, string Prefix, PersonData person)
        {
            var tempIdList = new List<returnErrorModel>();
            bool lb = false;

            try
            {

                string szuserId = Prefix + person.PersonId.ToString() + "-" + machine.MachineSN;
                bool isSuccess = false;
                var ret1 = false;
                var personInfo=  SetPersonInfo.Add(machine.lLoginID, person, szuserId);
                ret1 = personInfo.lb;


                //添加卡
                if (!string.IsNullOrEmpty(person.CardId) && ret1)
                {
                    var personCard = SetPersonCard.Add(machine.lLoginID, person.CardId, szuserId);

                    ret1 = ret1 && personCard.lb;
                    if (!ret1)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = personCard.erroStr });
                    }
                    
                }
                bool ret2 = false;
                if (ret1 && person.PhotoUrl != "" && person.UpdatePhoto)
                {
                    var per = await SetPersonFace.AddFaceAsync(machine.lLoginID, szuserId ,person.PhotoUrl);
                    ret2 = per.Success;
                    
                    isSuccess = ret2;
                    if (!isSuccess)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = per.ErrorMessage  });
                    }
                }
                // 更新tempIdList并返回成功信息
                if (isSuccess)
                {
                    // 移除旧的错误信息
                    tempIdList.RemoveAll(w => w.DataId == person.DataId);

                    // 根据不同的条件添加成功信息
                    if (person.UpdatePhoto == true && ret2 == true) // 照片更新成功
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                    else if (person.UpdatePhoto == true && (ret1 && ret2)) // 基本信息和照片更新成功
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                    else if (person.UpdatePhoto == false && !string.IsNullOrEmpty(person.CardId) && ret1) // 只有卡下发
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                    else if (!string.IsNullOrEmpty(person.CardId) && ret1)
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                    else if (ret1 && !person.UpdatePhoto && string.IsNullOrEmpty(person.CardId)) // 基本信息  无卡，无图
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "新增人员信息成功", ErrCode = 0 });
                    }
                }

                return (isSuccess, tempIdList);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"machineSn：{machine.MachineSN}；添加人员: {Prefix + person.PersonId}", ex);
                return (lb, tempIdList);
            }
        }

        /// <summary>

        /// <summary>

        /// <summary>
        /// 修改用户
        /// </summary>
        /// <param name="machine"></param>
        /// <param name="Prefix"></param>
        /// <param name="person"></param>
        /// <returns></returns>
        public static async Task<(bool, List<returnErrorModel>)> UpdatePerson(im_machine machine, string Prefix, PersonData person)
        {


            List<returnErrorModel> tempIdList = [];
            bool isSuccess = false;
            try
            {
                string szuserId = Prefix + person.PersonId.ToString() + "-" + machine.MachineSN;
                
                var ret1 = false;
                var personInfo = SetPersonInfo.Add(machine.lLoginID, person, szuserId);
                ret1 = personInfo.lb;
                if (!string.IsNullOrWhiteSpace(person.OldCardId))
                {
                    SetPersonCard.Del(machine.lLoginID, person.OldCardId);
                }

                //添加卡
                if (!string.IsNullOrEmpty(person.CardId) && ret1)
                {
                    

                    var personCard = SetPersonCard.Add(machine.lLoginID, person.CardId, szuserId);

                    ret1 = ret1 && personCard.lb;
                    if (!ret1)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = personCard.erroStr });
                    }

                }
                bool ret2 = false;
                if (ret1 && person.PhotoUrl != "" && person.UpdatePhoto)
                {
                    var per = await SetPersonFace.AddFaceAsync(machine.lLoginID, szuserId, person.PhotoUrl);
                    ret2 = per.Success;

                    isSuccess = ret2;
                    if (!isSuccess)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = per.ErrorMessage });
                    }
                }
                // 更新tempIdList并返回成功信息
                if (isSuccess)
                {
                    // 移除旧的错误信息
                    tempIdList.RemoveAll(w => w.DataId == person.DataId);

                    // 根据不同的条件添加成功信息
                    if (person.UpdatePhoto == true && ret2 == true) // 照片更新成功
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                    else if (person.UpdatePhoto == true && (ret1 && ret2)) // 基本信息和照片更新成功
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                    else if (person.UpdatePhoto == false && !string.IsNullOrEmpty(person.CardId) && ret1) // 只有卡下发
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                    else if (!string.IsNullOrEmpty(person.CardId) && ret1)
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                    else if (ret1 && !person.UpdatePhoto && string.IsNullOrEmpty(person.CardId)) // 基本信息  无卡，无图
                    {
                        tempIdList.Add(new returnErrorModel { DataId = person.DataId, Err = "设置人员信息成功", ErrCode = 0 });
                    }
                }



                return (true, tempIdList);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"machineSn：{machine.MachineSN}；更新人员: {Prefix + person.PersonId}", ex);
                return (false, tempIdList);
            }
        }


        #endregion


        /// <summary>
        /// 
        /// </summary>
        /// <param name="machine"></param>
        /// <param name="settings"></param>
        /// <returns></returns>
        public static async Task SyncDevicesAsync(im_machine machine, Settings settings, CancellationToken cancellationToken)
        {

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                var url = Common.GetUrl(settings.UpdateInfoUrl, machine.MachineSN);
                string urlDB = await PlatformApiClient.GetAsync(url, authorizationToken); // 异步调用 PostUrl
                if (!string.IsNullOrWhiteSpace(urlDB))
                {
                    var UpdateSetting = JsonHepler.FromJson<UpdateData<tv_settings>>(urlDB);
                    if (UpdateSetting == null)
                    {
                        return;
                    }
                    if (UpdateSetting.Status && UpdateSetting.Data != null)
                    {
                        if (UpdateSetting.Data.needInit)
                            if (!await AllInit(machine, settings)) // 异步调用 AllInit
                                return;
                        
                        if (UpdateSetting.Data.childCount > 0)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            await SortOperationAsync("10", settings.StudentUpdateDataUrl, 3, machine, settings); // 异步调用 SortOperation
                        }

                        if (UpdateSetting.Data.parentCount > 0)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            await SortOperationAsync("20", settings.ParentUpdateDataUrl, 4, machine, settings); // 异步调用 SortOperation

                        }

                        if (UpdateSetting.Data.staffCount > 0)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            await SortOperationAsync("30", settings.StaffUpdateDataUrl, 8, machine, settings); // 异步调用 SortOperation
                        }

                        
                        await SetAcsEvent(machine, settings);

                        if (!UpdateSetting.Data.needInit)
                        {
                            if (UpdateSetting.Data.doorCount > 0)
                            {
                                await SyncDoorData(machine, settings);
                            }
                        }

                        if (UpdateSetting.Data.LeaveSyncCount > 0 && !UpdateSetting.Data.needInit)
                        {
                            await SetLeaveSyncAsync(machine, settings);
                        }

                        
                        if (UpdateSetting.Data.LeaveResetSyncCount > 0 && !UpdateSetting.Data.needInit)
                        {
                            await SetLeaveResetSyncAsync(machine, settings);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
               

                LogHelper.Error("SyncDevicesAsync 操作失败", ex);
            }
        }


        /// <summary>
        /// 全部初始化
        /// </summary>
        public static async Task<bool> AllInit(im_machine machine, Settings settings)
        {
            try
            {
                bool ret1 = SetPersonCard.Clear(machine.lLoginID);
                bool ret2 = SetPersonInfo.Clear(machine.lLoginID,5000);
                bool ret3 = SetPersonInfo.PostManager(machine.lLoginID, machine.adminId, machine.adminName, machine.adminPwd);
                bool ret4 = SetPersonFace.Clear(machine.lLoginID);
                if (!(ret1 && ret2 && ret3&& ret4))
                    return false;
                //设置DoorOpenMethod(开门方式):

                bool lb = false;
                string name = "";
                for (int i = 1; i < 16; i++)
                {

                    switch (i)
                    {
                        case 1:
                            name = "家长";
                            break;
                            case 2:
                            name = "职工";
                            break;

                            default:
                            name = "门" + i;
                            break;
                    }

                    var doorData = new DoorData() { groupID = i, fromTime1 = "00:00:00", toTime1 = "00:00:10", name= name };

                    
                    lb = SetDoor.SetTime(machine.lLoginID, doorData);
                    
                    LogHelper.Error("设置门" + i + "时间；是否成功"+ lb);
                }

                #region 全天候不通行模板
                
                var doorData1 = new DoorData { groupID = 99, fromTime1 = "00:00:00", toTime1 = "00:00:03", name= "全天候不通行模板" };
                lb= SetDoor.SetTime(machine.lLoginID, doorData1);


                LogHelper.Error("设置门全天候不通行模板时间；是否成功" + lb);
                #endregion

                #region 全天候通行模板 

                var doorData2 = new DoorData { groupID = 98, fromTime1 = "00:00:00", toTime1 = "23:59:59" , name = "全天候通行模板" };
                lb= SetDoor.SetTime(machine.lLoginID, doorData2);

                LogHelper.Error("设置门全天候通行模板时间；是否成功" + lb);
                #endregion


                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                var url = Common.GetUrl(settings.ReturnInitUrl, machine.MachineSN);
                string urlDB = await PlatformApiClient.PutAsync(url, null, authorizationToken); // 异步调用 PostUrl


                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error("全部初始化：" ,ex);
                return false;
            }
        }


        /// <summary>
        /// 分类别更新人员信息操作
        /// </summary>
        /// <param name="Prefix"></param>
        /// <param name="Url"></param>
        /// <param name="ReturnDataType"></param>
        /// <param name="machine"></param>
        /// <returns></returns>
        private static async Task SortOperationAsync(string Prefix, string Url, int ReturnDataType, im_machine machine, Settings settings)
        {
            var successIdList = new List<string>();//成功ID列表
            var failIdList = new List<returnErrorModel>();//失败ID列表
            var tempIdList = new List<returnErrorModel>();//临时ID列表，当有成功的更新才进行结算
            string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
            var url = Common.GetUrl(Url, machine.MachineSN, settings.RecordNumber); //每次下发条数
            var urlDB = await PlatformApiClient.GetAsync(url, authorizationToken); // 异步调用 PostUrl


            if (!string.IsNullOrWhiteSpace(urlDB))
            {
                var UpdateData = JsonHepler.FromJson<UpdateData<List<PersonData>>>(urlDB);
                if (UpdateData != null && UpdateData.Status)
                {
                    // 队列模式：人员增 / 改 / 删先入队，设备下发与平台回执都交给后台任务
                    if (PlatformSyncQueueProvider.Enabled && PlatformSyncQueueProvider.Current is { } queue)
                    {
                        await EnqueuePersonBatchAsync(queue, machine, Prefix, ReturnDataType, UpdateData.Data, settings);
                        return;
                    }

                    var delRet = false;
                    var addRet = false;

                    var putRet = false;
                    string tempList = string.Empty;

                    var employeeNos = UpdateData.Data.Select(w => Prefix + w.PersonId).ToList();



                    var addList = UpdateData.Data.Where(w => w.Method == PersonMethod.Add).ToList();

                    var putList = UpdateData.Data.Where(w => w.Method == PersonMethod.Update).ToList();

                    var delList = UpdateData.Data.Where(w => w.Method == PersonMethod.Delete).ToList();


                    #region 删除
                    foreach (var item in delList)
                    {
                        delRet = DeletePerson(machine, Prefix, item, ref tempIdList);

                        if (delRet)
                        {
                            successIdList.Add(item.DataId.ToString());
                        }
                        else
                        {
                            failIdList.AddRange(tempIdList);
                        }
                    }
                    #endregion


                    #region 添加

                    foreach (var item in addList)
                    {
                        (addRet, tempIdList) = await AddPerson(machine, Prefix, item);


                        if (addRet)
                        {
                            successIdList.Add(item.DataId.ToString());
                        }
                        else
                        {
                            failIdList.AddRange(tempIdList);
                        }
                    }


                    #endregion

                    #region 更新
                    foreach (var item in putList)
                    {
                        

                        (putRet, tempIdList) = await UpdatePerson(machine, Prefix, item);
                        if (putRet)
                        {
                            successIdList.Add(item.DataId.ToString());
                        }
                        else
                        {
                            failIdList.AddRange(tempIdList);
                        }
                    }
                    #endregion
                    if (successIdList.Count > 0)
                    {
                        authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                        tempList = string.Join(",", successIdList);
                        url = Common.GetReturnUrl(settings.ReturnDataUrl, machine.MachineSN, tempList, ReturnDataType);

                        await PlatformApiClient.PutAsync(url, null, authorizationToken); // 异步调用 WebPost
                    }
                    if (failIdList.Count > 0)
                    {
                        authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                        tempList = string.Empty;
                        url = Common.GetReturnUrl(settings.ReturnErrorUrl, machine.MachineSN, null, ReturnDataType);
                        await PlatformApiClient.PutAsync(url, failIdList, authorizationToken); // 异步调用 PostUrl
                    }

                    await Task.Delay(5000);
                }
            }

        }



        #region 门禁
        /// <summary>
        /// 处理删除类型的门禁数据（供队列模式执行器复用）。
        /// </summary>
        public static void HandleDeleteDoorData(im_machine machine, DoorData doorItem, List<int> successDataIds, List<ErrInfo> failureDataList)
        {
            const string DefaultTimeFrom = "00:00:00";
            const string DefaultTimeTo = "00:01:00";
            const string ErrorMsgTemplateTime = "设置计划模板或者设置计划时间失败";

            // 重置时间参数
            doorItem.fromTime1 = DefaultTimeFrom;
            doorItem.toTime1 = DefaultTimeTo;
            doorItem.fromTime2 = string.Empty;
            doorItem.toTime2 = string.Empty;
            doorItem.fromTime3 = string.Empty;
            doorItem.toTime3 = string.Empty;
            doorItem.fromTime4 = string.Empty;
            doorItem.toTime4 = string.Empty;

            // 设置门禁时间
            if (!SetDoor.SetTime(machine.lLoginID, doorItem))
            {
                failureDataList.Add(new ErrInfo { DataId = doorItem.dataId, Err = ErrorMsgTemplateTime });
                return;
            }

            // 处理成功，记录ID
            successDataIds.Add(doorItem.dataId);
        }
        /// <summary>
        /// 上报门禁数据处理结果
        /// </summary>
        private static async Task ReportDoorDataProcessResult(Settings settings, string machineSN, List<int> successDataIds, List<ErrInfo> failureDataList)
        {
            if (successDataIds.Count == 0 && failureDataList.Count == 0)
            {
                return;
            }
            PutDoorUpdateData reportData = new ()
            {
                FailureData = failureDataList,
                SuccessDataIds = successDataIds
            };

            try
            {

                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                string response = await PlatformApiClient.PutAsync(settings.DoorUpdateDataUrl, reportData, authorizationToken);
                if (!string.IsNullOrWhiteSpace(response))
                {
                    var reportResult = JsonHepler.FromJson<UpdateData<bool>>(response);
                    LogHelper.Error($"上报结果 - 错误类型：{reportResult.ErrType}");
                    LogHelper.Error($"上报结果 - 消息：{reportResult.Message}");
                    LogHelper.Error($"上报结果 - 状态：{reportResult.Status}");
                }

            }
            catch (Exception ex)
            {
                LogHelper.Error("上报门禁处理结果异常：" ,ex);
            }
        }

        /// <summary>
        /// 处理新增/更新门禁（供队列模式执行器复用：设备报文与直发模式完全一致）。
        /// </summary>
        public static void HandleAddOrUpdateDoor(im_machine machine,
            DoorData doorItem,
            DateTime currentTime, List<int> successDataIds, List<ErrInfo> failureDataList)
        {
            OperationDoorResult operationDoorResult = new()
            {
                Success = false,
                IssueCardHoliday = null,
            };
            List<bool> lb = [];


            // 构建门禁数据
            var doorData = new DoorData
            {
                groupID = doorItem.groupID,

                method = doorItem.method,
                TimePeriods = doorItem.TimePeriods,
                fromTime1 = doorItem.fromTime1,
                toTime1 = doorItem.toTime1,
                fromTime2 = doorItem.fromTime2,
                fromTime3 = doorItem.toTime2,
                fromTime4 = doorItem.fromTime3,
                toTime2 = doorItem.toTime2,
                toTime3 = doorItem.toTime3,
                toTime4 = doorItem.toTime4,
            };

            // 配置门禁模板和时段

            var ret = SetDoor.SetTime(machine.lLoginID, doorData);

            if (!ret)
            {
                failureDataList.Add(new ErrInfo { DataId = doorItem.dataId, Err = "设置计划模板或者设置计划时间失败" });
                return;
            }
            else
            {
                successDataIds.Add(doorItem.dataId);
            }


        }

        private static async Task SyncDoorData(im_machine machine, Settings settings)
        {
            const int MethodAddUpdate = 1;
            const int MethodAddUpdate2 = 2;
            const int MethodDelete = 3;


            try
            {
                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                string apiUrl = Common.GetUrl(settings.DoorUpdateDataUrl, machine.MachineSN, 1);

                string responseData = await PlatformApiClient.GetAsync(apiUrl, authorizationToken);
                if (string.IsNullOrWhiteSpace(responseData))
                {
                    return;
                }



                var updateSetting = JsonHepler.FromJson<UpdateData<List<DoorData>>>(responseData);
                if (updateSetting == null || !updateSetting.Status || updateSetting.Data == null || updateSetting.Data.Count == 0)
                {

                    return;
                }

                // 队列模式：门禁操作先入队，入队失败项立即回传失败
                if (PlatformSyncQueueProvider.Enabled && PlatformSyncQueueProvider.Current is { } queue)
                {
                    await EnqueueDoorBatchAsync(queue, machine, updateSetting.Data, settings);
                    return;
                }

                List<int> successDataIds = [];
                List<ErrInfo> failureDataList = [];



                foreach (var doorItem in updateSetting.Data)
                {
                    try
                    {
                        if (doorItem.method == MethodAddUpdate || doorItem.method == MethodAddUpdate2)
                        {
                             HandleAddOrUpdateDoor(machine, doorItem, DateTime.Now, successDataIds, failureDataList);
                        }
                        else if (doorItem.method == MethodDelete)
                        {
                            HandleDeleteDoorData(machine, doorItem, successDataIds, failureDataList);
                        }
                        else
                        {
                            failureDataList.Add(new ErrInfo
                            {
                                DataId = doorItem.dataId,
                                Err = $"不支持的操作类型：{doorItem.method}"
                            });
                        }
                    }
                    catch (Exception ex)
                    {

                        failureDataList.Add(new ErrInfo
                        {
                            DataId = doorItem.dataId,
                            Err = $"处理门禁数据时发生异常：{ex.Message}"
                        });
                    }
                }
                await ReportDoorDataProcessResult(settings, machine.MachineSN, successDataIds, failureDataList);

            }
            catch (Exception ex)
            {

                LogHelper.Error($"SyncDoorData：{machine.MachineSN}", ex);
            }
        }



        #endregion


        #region 请假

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
                var url = Common.GetUrl(settings.LeaveSyncDatas, machine.MachineSN, settings.RecordNumber); //每次下发条数
                var urlDB = await PlatformApiClient.GetAsync(url, authorizationToken); // 异步调用 PostUrl
                if (!string.IsNullOrWhiteSpace(urlDB))
                {
                    var UpdateSetting = JsonHepler.FromJson<UpdateData<List<HaiKangLeaveSyncData>>>(urlDB);
                    if (UpdateSetting == null)
                    {
                        return;
                    }

                    // 队列模式：请假先入队，设备下发成功后再由回执任务回传
                    if (PlatformSyncQueueProvider.Enabled && PlatformSyncQueueProvider.Current is { } queue)
                    {
                        await EnqueueLeaveSyncBatchAsync(queue, machine, UpdateSetting.Data, settings);
                        return;
                    }

                    var succeedIds = new List<Guid>();

                    foreach (var item in UpdateSetting.Data)
                    {
                        Person person = new()
                        {
                            PersonId = item.PersonId,
                            PlanTemplateNo = item.PlanTemplateNo,
                            BeginTime = item.BeginTime,
                            EndTime = item.EndTime,
                            PersonType = item.PersonType,
                            ValidEnable = true,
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

                        string szUserId= type +  item.PersonId.ToString() +"-"+ machine.MachineSN;
                        var da = SetPersonInfo.Set(machine.lLoginID, person, szUserId);
                        if (da.lb)
                        {
                            succeedIds.Add(item.Id);
                        }


                    }
                   
                    if (succeedIds.Count > 0)
                    {
                        authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                        url = Common.GetUrl(settings.UpdateLeave, machine.MachineSN); //每次下发条数
                        urlDB = await PlatformApiClient.PutAsync(url, succeedIds, authorizationToken); // 异步调用 PostUrl


                    }


                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"MachineSN：{machine.MachineSN}， 设置请假同步数据异常：" ,ex);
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
                var url = Common.GetUrl(settings.LeaveResetSyncDatas, machine.MachineSN, settings.RecordNumber); //每次下发条数
                var urlDB = await PlatformApiClient.GetAsync(url, authorizationToken); // 异步调用 PostUrl
                if (!string.IsNullOrWhiteSpace(urlDB))
                {
                    var UpdateSetting = JsonHepler.FromJson<UpdateData<List<HaiKangLeaveSyncData>>>(urlDB);
                    if (UpdateSetting == null)
                    {
                        return;
                    }

                    // 队列模式：请假恢复先入队，设备下发成功后再由回执任务回传
                    if (PlatformSyncQueueProvider.Enabled && PlatformSyncQueueProvider.Current is { } queue)
                    {
                        await EnqueueLeaveResetBatchAsync(queue, machine, UpdateSetting.Data, settings);
                        return;
                    }

                    var succeedIds = new List<Guid>();

                    foreach (var item in UpdateSetting.Data)
                    {
                        Person person = new()
                        {
                            PersonId = item.PersonId,

                            BeginTime = "2017-08-01T17:30:08",
                            EndTime = "2030-08-01T17:30:08",
                            PersonType = item.PersonType,
                            ValidEnable = false,
                            PlanTemplateNo = item.PlanTemplateNo,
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
                            succeedIds.Add(item.Id);
                        }


                    }

                    if (succeedIds.Count > 0)
                    {
                        authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                        url = Common.GetUrl(settings.UpdateReset, machine.MachineSN); //每次下发条数
                        urlDB = await PlatformApiClient.PutAsync(url, succeedIds, authorizationToken); // 异步调用 PostUrl
                    }


                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"MachineSN：{machine.MachineSN}， 设置请假恢复数据：", ex);
               
            }
        }



        #endregion


        #region 队列模式（入队辅助）

        /// <summary>
        /// 队列模式：把本轮人员增 / 改 / 删全部入队（顺序与直发模式一致：删除 → 新增 → 更新）。
        /// 入队失败的项<b>立即回传失败</b>（平台可重试），入队成功的项由
        /// <c>Customize/PlatformReceiptJob</c> 在整批下发结束后统一回执。
        /// </summary>
        private static async Task EnqueuePersonBatchAsync(
            PlatformSyncQueue queue,
            im_machine machine,
            string prefix,
            int returnDataType,
            List<PersonData>? data,
            Settings settings)
        {
            if (data == null || data.Count == 0)
            {
                return;
            }

            string batchId = PlatformSyncQueue.NewBatchId();
            var enqueueFailures = new List<returnErrorModel>();

            var ordered = data
                .Where(item => item.Method is PersonMethod.Delete or PersonMethod.Add or PersonMethod.Update)
                .OrderBy(item => item.Method switch
                {
                    PersonMethod.Delete => 0,
                    PersonMethod.Add => 1,
                    _ => 2,
                })
                .ToList();

            foreach (var item in ordered)
            {
                if (!await queue.TryEnqueuePersonAsync(machine, prefix, item, item.Method, returnDataType, batchId))
                {
                    enqueueFailures.Add(new returnErrorModel { DataId = item.DataId, Err = "加入下发队列失败" });
                }
            }

            if (enqueueFailures.Count > 0)
            {
                string authorizationToken = PlatformApiClient.CreateToken(settings.WebCheckCode1);
                string url = Common.GetReturnUrl(settings.ReturnErrorUrl, machine.MachineSN, null, returnDataType);
                await PlatformApiClient.PutAsync(url, enqueueFailures, authorizationToken);
            }
        }

        /// <summary>
        /// 队列模式：把本轮门禁操作入队；入队失败 / 操作类型不支持的项立即回传失败
        /// （门禁回执报文是 <c>PutDoorUpdateData</c>，成功项留待整批结束后回执）。
        /// </summary>
        private static async Task EnqueueDoorBatchAsync(
            PlatformSyncQueue queue,
            im_machine machine,
            List<DoorData> data,
            Settings settings)
        {
            const int methodAddUpdate = 1;
            const int methodAddUpdate2 = 2;
            const int methodDelete = 3;

            string batchId = PlatformSyncQueue.NewBatchId();
            var failures = new List<ErrInfo>();

            foreach (var doorItem in data)
            {
                if (doorItem.method is not (methodAddUpdate or methodAddUpdate2 or methodDelete))
                {
                    failures.Add(new ErrInfo { DataId = doorItem.dataId, Err = $"不支持的操作类型：{doorItem.method}" });
                    continue;
                }

                if (!await queue.TryEnqueueDoorAsync(machine, doorItem, batchId))
                {
                    failures.Add(new ErrInfo { DataId = doorItem.dataId, Err = "加入下发队列失败" });
                }
            }

            if (failures.Count > 0)
            {
                await ReportDoorDataProcessResult(settings, machine.MachineSN, new List<int>(), failures);
            }
        }

        /// <summary>队列模式：请假下发入队。</summary>
        private static async Task EnqueueLeaveSyncBatchAsync(
            PlatformSyncQueue queue,
            im_machine machine,
            List<HaiKangLeaveSyncData>? data,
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
                    PlanTemplateNo = item.PlanTemplateNo,
                    BeginTime = item.BeginTime,
                    EndTime = item.EndTime,
                    PersonType = item.PersonType,
                    ValidEnable = true,
                    PersonName = item.PersonName,
                    HolidayGroupCode = item.HolidayGroupCode,
                };

                string userId = BuildUserId(item.PersonType, item.PersonId, machine.MachineSN);

                if (!await queue.TryEnqueueLeaveAsync(machine, person, userId, authRule: false, reset: false, item.Id, batchId))
                {
                    LogHelper.Warn($"设备{machine.MachineSN} 请假入队失败：{userId}（平台数据 {item.Id}）");
                }
            }
        }

        /// <summary>队列模式：请假恢复入队。</summary>
        private static async Task EnqueueLeaveResetBatchAsync(
            PlatformSyncQueue queue,
            im_machine machine,
            List<HaiKangLeaveSyncData>? data,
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
                    PlanTemplateNo = item.PlanTemplateNo,
                    PersonName = item.PersonName,
                    HolidayGroupCode = item.HolidayGroupCode,
                };

                string userId = BuildUserId(item.PersonType, item.PersonId, machine.MachineSN);

                if (!await queue.TryEnqueueLeaveAsync(machine, person, userId, authRule: false, reset: true, item.Id, batchId))
                {
                    LogHelper.Warn($"设备{machine.MachineSN} 请假恢复入队失败：{userId}（平台数据 {item.Id}）");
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
