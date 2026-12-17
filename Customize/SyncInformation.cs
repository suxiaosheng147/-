using DaHuaMachineDocking.Distribute;
using DaHuaMachineDocking.Model;
using DahuaMachineDocking.WebApi.DeviceOps;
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
        public static async Task<bool> DeletePerson(im_machine machine, string Prefix, PersonData person, List<returnErrorModel> tempIdList)
        {
            try
            {
                var result = await DeviceOperationsProvider.Current.DeletePersonAsync(machine, Prefix, person);

                if (result.Success)
                {
                    return true;
                }

                var errors = result.Data;
                if (errors != null && errors.Count > 0)
                {
                    tempIdList.AddRange(errors);
                }
                else
                {
                    tempIdList.Add(new returnErrorModel()
                    {
                        DataId = person.DataId,
                        Err = result.Message ?? "删除失败",
                        ErrCode = 0,
                    });
                }
                return false;

            }
            catch (Exception ex)
            {

                LogHelper.Error($"machineSn：{machine.MachineSN}；删除人员: {Prefix+ person.PersonId}",ex );
                return false;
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

                // 人员基本信息 → 门面 IssuePersonAsync
                var personResult = await DeviceOperationsProvider.Current.IssuePersonAsync(machine, Prefix, person);
                ret1 = personResult.Success;
                if (personResult.Success && personResult.Data != null)
                {
                    tempIdList.AddRange(personResult.Data);
                }
                else if (!personResult.Success)
                {
                    tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = personResult.Message ?? "人员基本信息下发失败" });
                }

                //添加卡
                if (!string.IsNullOrEmpty(person.CardId) && ret1)
                {
                    var cardResult = await DeviceOperationsProvider.Current.IssueCardAsync(machine, person.CardId, szuserId);
                    ret1 = ret1 && cardResult.Success;
                    if (!ret1)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = cardResult.Message ?? "卡下发失败" });
                    }

                }
                bool ret2 = false;
                if (ret1 && person.PhotoUrl != "" && person.UpdatePhoto)
                {
                    var faceResult = await DeviceOperationsProvider.Current.IssueFaceAsync(machine, szuserId, person.PhotoUrl);
                    ret2 = faceResult.Success;

                    isSuccess = ret2;
                    if (!isSuccess)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = faceResult.Message ?? "人脸下发失败" });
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
                // 人员基本信息 → 门面 IssuePersonAsync
                var personResult = await DeviceOperationsProvider.Current.IssuePersonAsync(machine, Prefix, person);
                ret1 = personResult.Success;
                if (!string.IsNullOrWhiteSpace(person.OldCardId))
                {
                    await DeviceOperationsProvider.Current.DeleteCardAsync(machine, person.OldCardId);
                }

                //添加卡
                if (!string.IsNullOrEmpty(person.CardId) && ret1)
                {



                    var cardResult = await DeviceOperationsProvider.Current.IssueCardAsync(machine, person.CardId, szuserId);

                    ret1 = ret1 && cardResult.Success;
                    if (!ret1)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = cardResult.Message ?? "卡下发失败" });
                    }

                }
                bool ret2 = false;
                if (ret1 && person.PhotoUrl != "" && person.UpdatePhoto)
                {
                    var faceResult = await DeviceOperationsProvider.Current.IssueFaceAsync(machine, szuserId, person.PhotoUrl);
                    ret2 = faceResult.Success;

                    isSuccess = ret2;
                    if (!isSuccess)
                    {
                        tempIdList.Add(new returnErrorModel() { DataId = person.DataId, Err = faceResult.Message ?? "人脸下发失败" });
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
        /// 全部初始化（逻辑已内联到门面 InitAsync，此处转发）
        /// </summary>
        public static async Task<bool> AllInit(im_machine machine, Settings settings)
        {
            try
            {
                var result = await DeviceOperationsProvider.Current.InitAsync(machine);
                return result.Success;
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
                        delRet = await DeletePerson(machine, Prefix, item, tempIdList);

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
        public static async Task HandleDeleteDoorData(im_machine machine, DoorData doorItem, List<int> successDataIds, List<ErrInfo> failureDataList)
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

            // 设置门禁时间 → 门面 SetDoorTimeAsync
            var result = await DeviceOperationsProvider.Current.SetDoorTimeAsync(machine, doorItem);
            if (!result.Success)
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
        public static async Task HandleAddOrUpdateDoor(im_machine machine,
            DoorData doorItem,
            DateTime currentTime, List<int> successDataIds, List<ErrInfo> failureDataList)
        {
            // 构建门禁数据（注意：字段错配 fromTime3=toTime2/fromTime4=fromTime3 是既有报文格式，原样保留）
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

            // 配置门禁模板和时段 → 门面 SetDoorTimeAsync
            var result = await DeviceOperationsProvider.Current.SetDoorTimeAsync(machine, doorData);

            if (!result.Success)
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
                             await HandleAddOrUpdateDoor(machine, doorItem, DateTime.Now, successDataIds, failureDataList);
                        }
                        else if (doorItem.method == MethodDelete)
                        {
                            await HandleDeleteDoorData(machine, doorItem, successDataIds, failureDataList);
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
                        string type = DevicePolicy.TryToDeviceUserPrefix(item.PersonType);

                        string szUserId= type +  item.PersonId.ToString() +"-"+ machine.MachineSN;
                        var leaveResult = await DeviceOperationsProvider.Current.SyncPlatformLeaveAsync(machine, person, szUserId);
                        if (leaveResult.Success)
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

                        string type = DevicePolicy.TryToDeviceUserPrefix(item.PersonType);

                        string szUserId = type + item.PersonId.ToString() + "-" + machine.MachineSN;
                        var leaveResult = await DeviceOperationsProvider.Current.SyncPlatformLeaveAsync(machine, person, szUserId);
                        if (leaveResult.Success)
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
            string type = DevicePolicy.TryToDeviceUserPrefix(personType);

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


                        var recordsResult = await DeviceOperationsProvider.Current.QueryDoorRecordsAsync(machine, startTime, endTime);
                        var da = recordsResult.Success ? recordsResult.Data : null;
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
