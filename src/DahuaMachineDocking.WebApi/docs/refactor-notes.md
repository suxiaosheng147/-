# 重构与迁移说明

> 本文以**当前最新代码状态**为准，描述本项目从"单项目直发"演进为"三层分离"后的最终形态。
> 行为口径以代码为准；本文不记录过程中未提交的工作区改动。
> 分层设计见 [架构设计](architecture.md)，路由变更见 [API 迁移说明](api-migration.md)。

## 1. 一句话总结

把原先塞在一个 WebApi 项目里的**大华 SDK 调用**、**平台同步业务**、**HTTP 宿主**拆成四个单向依赖的项目，并在拆分过程中完成 DTO 分层、消除反向依赖、恢复三处与改造前不一致的行为，保证设备报文、平台接口报文、时序与旧任务数据**完全等价**。

## 2. 改造前后对照

### 2.1 项目结构

改造前：单个 `DahuaMachineDocking.WebApi`，设备 SDK 代码、平台同步逻辑、Controller 混在一起，`LegacyModels/` 同时承载设备 DTO 与平台 wire DTO。

改造后（当前）：

| 项目 | 程序集 | 依赖 | 内容 |
|---|---|---|---|
| `NetSDKCS` | `NetSDKCS` | — | 大华 P/Invoke 原生封装 |
| `Dahua.Sdk` | `Dahua.Sdk` | `NetSDKCS` | 设备会话与门面、SDK 拼装、设备侧 DTO、平台无关出口契约、设备配置 `Settings` |
| `Dahua.Platform` | `Dahua.Platform` | `Dahua.Sdk` | 平台适配器（KrSetting）、同步编排、命令应用、平台 wire DTO、平台回执 |
| `DahuaMachineDocking.WebApi` | `DahuaMachineDocking.WebApi` | 上述三者 | Controllers / 中间件 / 模块 / 定时任务 / 事件管线 / 任务与事件库 / 配置 |

依赖方向单向：`WebApi → Platform → Sdk → NetSDKCS`（宿主同时直接引用 `NetSDKCS` 仅用于原生 dll 复制）。三个业务项目目标框架均为 .NET 8。

### 2.2 被删除／迁移的旧代码（来自 git 历史）

| 旧位置 | 处理 |
|---|---|
| `Customize/SyncInformation.cs`（约 1067 行） | 删除；逻辑上移到 `Dahua.Platform` 的编排与命令应用 |
| `Customize/SyncAuthRuleInformation.cs`（约 1018 行） | 同上 |
| `Customize/PlatformReceiptJob.cs`（宿主内约 438 行版本） | 删除；由 `Dahua.Platform` 回执能力 + 宿主 Job 编排替代 |
| `LegacyModels/Model.cs`、`LegacyModels/PersonData.cs` | 按归属拆分：设备类型进 `Dahua.Sdk`，平台 wire DTO 进 `Dahua.Platform/KrSetting/KrPlatformDtos/` |
| `Services/DahuaSdkService.cs` 等 SDK 代码 | 物理移入 `Dahua.Sdk/` |
| `Services/EventPipeline/AccessControlErrorCodes.cs`、`AccessControlOpenMethods.cs`、`DahuaEventMapper.cs` | 移入 `Dahua.Sdk/`（设备协议码表属底座） |

## 3. 三刀切分（边界决策）

### 3.1 刀①：设备门面去掉平台语义

`Dahua.Sdk` 的 `IDeviceOperations` 只保留通用设备能力，不再包含认证规则回执专用类型与平台命名入参。平台特有的"认证人员三段明细""门禁时段/假日回执明细"由 `Dahua.Platform/Contracts/PlatformCommandApplier` 用通用能力组合出来——**行为口径不变，只是实现位置移动**。设备侧不再拼装平台工号规则（如前缀），改由调用方传入完整 `szUserId`。

### 3.2 刀②：SDK 底座断开反向依赖

底座不得认识事件管线 / 任务队列 / 下游转发。做法是在底座定义**平台无关的出口契约**，宿主实现、底座调用（`Dahua.Sdk/DeviceOps/IDeviceEventSink.cs`）：

- `IDeviceEventSink.OnAccessEvent(string deviceSn, SnapEventRawInfo info, byte[]? picture, DateTime eventTime)` —— 底座用 `DahuaEventMapper.ToRawInfo` 把 SDK 的 `NET_DEV_EVENT_ACCESS_CTL_INFO` 投影成 `SnapEventRawInfo`（底座内定义的业务快照），交给宿主；
- `IDeviceStatusListener.OnDeviceOffline(string deviceSn)` —— 设备掉线通知。

`DahuaSdkService` 不再直接注入 `DeviceTaskQueue` / `AcsEventPublisher` / 抓拍投递服务；宿主用 `DeviceEventBridge`（`Services/DeviceEventBridge.cs`）同时实现这两个接口：`OnAccessEvent` 转给 `SnapEventIngestService.Ingest`，`OnDeviceOffline` 转给 `DeviceTaskQueue.FailUnfinishedByDeviceAsync`。验证口径：在 `Dahua.Sdk/` 中检索 `DeviceTaskQueue` / `AcsEventPublisher` / 业务服务名应为空。

### 3.3 刀③：平台与 Job 不再持有 `im_machine`

底座通过 `Dahua.Sdk/DeviceOps/DeviceConnection.cs` 暴露平台无关的**纯设备模型** `DeviceConnection`（SN / IP / 端口 / 上线时间 / admin 三件套），作为底座与业务层之间唯一的"在线设备"载体；KR 平台机器业务字段（`im_machine`）明确不属于该模型。

平台编排与队列签名统一改用 `DeviceConnection`（如 `PlatformSyncOrchestrator.SyncDeviceAsync(DeviceConnection machine, ...)`），不再把平台机器实体 `im_machine` 作为跨层参数。当前 `im_machine` 仅残留在 `Dahua.Platform/Model.cs` 作为平台层的遗留定义（已无代码引用），属可清理的死代码，不影响依赖方向。

平台与宿主的入队解耦则通过端口倒置：平台定义 `IPlatformTaskEnqueuer`，由宿主 `Services/PlatformTaskEnqueuer.cs` 实现并注册，平台内核不认识宿主的 `DeviceTaskQueue`。

## 4. DTO 分层

| 侧 | 位置 | 说明 |
|---|---|---|
| 设备侧 | `Dahua.Sdk` 中的 `Dtos/DeviceModels`、`DeviceRequests.cs`、`AccessQueryModels.cs`、`ScheduleModels.cs`、`DeviceStatusModels.cs` | 平台无关，不参与平台序列化，无 `[JsonProperty]` |
| 平台侧 | `Dahua.Platform/KrSetting/KrPlatformDtos/` | 平台拉取/回执 wire DTO，保留全部 `[JsonProperty]` 与属性名，Newtonsoft 序列化口径不变 |
| 平台无关模型 | `Dahua.Platform/Contracts/PlatformModels.cs` | 两侧唯一交互模型 |

关键点：

- 平台拉取仍走 `JsonHepler.FromJson`（Newtonsoft），`KrPlatformDtos.PersonData` 的 `[JsonProperty("dataId")]` / `[JsonProperty("webId")]` 等标注逐字保留；
- 平台回执仍走 `HttpHelper` 的 `JsonConvert.SerializeObject`（Newtonsoft），PascalCase 属性名不变；
- 旧任务兼容类型 `OperationMachineResult`（含 `IssuePersonInfoResult` 等嵌套）保留类名与 JSON 形状，旧回执数据仍可反序列化。

## 5. 平台同步能力与行为等价口径

`Dahua.Platform` 通过 `IPlatformIntegration` 契约对接平台，当前 provider 为 `KrSetting`（配置 `Platform:Provider`）。同步编排 `PlatformSyncOrchestrator` 覆盖：

- **人员同步**：按类别 `01 → 02 → 03` 逐类"拉取 → 执行 → 回执 → `Task.Delay(5000)`"，每类一个 batchId；认证模式按认证规则人员单批处理；
- **门禁 / 请假 / 事件同步**：请求与回执报文保持原口径；
- **队列模式**：每批任务入队带独立 `ReceiptBatchId` / `ReceiptChannel` / `ReceiptMetaJson`，由 `PlatformReceiptJob` 按批次回执，详见 [队列模式](queue-mode.md)。

行为等价的三处重点（改造中曾出现偏差，已按原行为恢复）：

1. **人员同步粒度**：按类别交错执行、每类一个 batchId、每类之后 `Delay(5000)`（不带取消令牌）；
2. **队列失败文案**：固定值（"人员同步失败" / "门禁同步失败" / "请假下发失败" 等），不使用动态拼接；
3. **HTTP 取消令牌**：平台 HTTP 调用不向下透传取消令牌；取消检查只保留在类别边界，避免"已拉数据未回执丢失"。

> 硬约束：设备报文/SDK 参数/时序、平台 HTTP URL/查询串/请求体/序列化口径、5s 类别节奏、失败文案、旧任务载荷兼容——全部保持。行为基准见 `.zcode/plans/plan-sess_755f9630-*.md` 的 D1/D2/D3。

## 6. 配置变化

- 平台接口地址从旧 `Settings` 节收敛到 **`Platform:KrSetting`**（平台接口配置的唯一来源）；
- `Dahua:Device` 成为设备运行时配置的唯一来源（登录凭据、注册地址/端口、抓拍图目录/外链）；
- 事件库、事件队列、任务库、鉴权库统一放在 `Dahua:*` 下，均支持 `Sqlite / MySql / SqlServer`；
- 队列模式总开关 `Platform:KrSetting:QueueMode:Enabled`（当前配置 `true`；改造前默认关闭为直发行为）；
- 日志从 log4net 改为 **NLog**（`nlog.config`），业务日志落 `<Dahua:Logging:Directory>/log/<类名>/<日期>/<小时>.log`。

完整配置节说明见 [README · 配置要点](../README.md#配置要点) 与 `appsettings.json` 内注释。

## 7. 兼容性与回退

| 关注点 | 现状 |
|---|---|
| 旧路由 `/api/v1/*` | 已下线（返回 404），新路由对照见 [api-migration.md](api-migration.md) |
| 旧响应结构 `{status, errType, ...}` | 改为 `{success, code, message, data}`，见 [api-migration.md](api-migration.md) |
| 旧任务数据 | `DeviceTask` 保留旧载荷字段；`OperationMachineResult` JSON 形状不变，旧回执可继续发送 |
| 队列模式回退 | `Platform:KrSetting:QueueMode:Enabled=false` 重启即回到同步直发；已入队任务继续执行完，不丢数据，详见 [queue-mode.md](queue-mode.md) |
| 旧抓拍暂存表 `SnapPendingEvents` | 代码不再读写，可手工 `DROP TABLE`；历史事件依赖对账补齐，详见 [event-ingest.md](event-ingest.md) |
| 旧控制台版本 `Dahua.Face-DaHuaMachineDocking` | 必须先停掉，否则两个进程同时接收设备注册、重复登录与上报（见 [部署说明](../部署说明.md)） |

## 8. 验证清单

构建与静态检查：

- [ ] `dotnet build DahuaMachineDocking.WebApi.sln -c Release`：0 错误（当前实测 0 警告 0 错误）
- [ ] `Dahua.Sdk/` 中不出现 `DeviceTaskQueue` / `AcsEventPublisher` / 抓拍投递服务等业务类型
- [ ] 平台编排/队列签名使用 `DeviceConnection`，不再把 `im_machine` 作为跨层参数（残留的 `Dahua.Platform/Model.cs` 定义已无引用，可清理）
- [ ] `KrPlatformDtos/` 之外无平台 wire DTO 定义；平台拉取/回执反序列化均指向 `KrPlatformDtos`

运行与行为验证：

- [ ] 普通人员三类 `01→02→03` 拉取/回执/5s 节奏、队列模式每类一个 batchId — 改造前后抓包/日志一致
- [ ] 认证人员 / 门禁 / 请假 / 事件请求与回执报文一致；失败文案为固定值
- [ ] 构造旧载荷任务（`ReceiptChannel` / `ReceiptMetaJson` / 旧 `OperationMachineResult` JSON），回执可正常发送
- [ ] 门禁事件端到端：SDK 回调 → 出口契约 → 宿主桥接 → 落库 / 转发
- [ ] `GET /health`、`GET /api/system/sdk`、`GET /api/devices`、`GET /api/events/status` 正常，定时任务日志无异常
