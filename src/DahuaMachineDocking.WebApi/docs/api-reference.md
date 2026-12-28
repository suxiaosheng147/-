# API 接口参考

> 适用：当前版本（`Dahua.Sdk` / `Dahua.Platform` / `DahuaMachineDocking.WebApi` 三层拆分后）。
> 本文逐条列出对外 HTTP 接口的路由、入参与返回。**字段级口径以源码为准**，行号见文末各表。
> 历史路由对照与破坏性变更见 [api-migration.md](api-migration.md)。

## 目录

- [1. 全局约定](#1-全局约定)
- [2. 认证鉴权](#2-认证鉴权)
- [3. 统一响应格式](#3-统一响应格式)
- [4. 接口清单](#4-接口清单)
  - [4.1 接口鉴权 `/api/auth`](#41-接口鉴权-apiauth)
  - [4.2 设备管理 `/api/devices`](#42-设备管理-apidevices)
  - [4.3 人员下发 `/api/access-control/persons`](#43-人员下发-apiaccess-controlpersons)
  - [4.4 卡下发 `/api/access-control/cards`](#44-卡下发-apiaccess-controlcards)
  - [4.5 人脸下发 `/api/access-control/faces`](#45-人脸下发-apiaccess-controlfaces)
  - [4.6 门禁 `/api/access-control/doors`](#46-门禁-apiaccess-controldoors)
  - [4.7 时间计划 `/api/access-control/plan-templates`](#47-时间计划-apiaccess-controlplan-templates)
  - [4.8 考勤记录 `/api/access-control/events`](#48-考勤记录-apiaccess-controlevents)
  - [4.9 门禁事件 `/api/events`](#49-门禁事件-apievents)
  - [4.10 任务 `/api/tasks`](#410-任务-apitasks)
  - [4.11 系统 `/api/system`](#411-系统-apisystem)
  - [4.12 配置种子 `/api/config-seed`](#412-配置种子-apiconfig-seed)
  - [4.13 健康检查与监控](#413-健康检查与监控)
- [5. 异步任务模型](#5-异步任务模型)
- [6. DTO 字段参考](#6-dto-字段参考)
- [7. 错误语义](#7-错误语义)

---

## 1. 全局约定

- 技术栈：.NET 8，入口 `Program.cs`。
- 请求/响应媒体类型：`application/json`。
- **JSON 口径**：camelCase、`UnsafeRelaxedJsonEscaping`（中文不转义为 `\uXXXX`）、枚举按 camelCase 字符串输出。
  `DeviceTask` 类上用 `[JsonPropertyName]` 显式固定字段名，不受全局 camelCase 影响。
- 管道装配顺序：`UseDahuaApi()` → `UseDahuaApiAuth()` → `MapDahuaApi()`（`Program.cs:96-98`）。
- 模型校验失败统一返回 `ApiResponse` + HTTP 400。
- 未捕获异常统一由 `ApiExceptionMiddleware` 转成 `ApiResponse`：业务异常按自带状态码/业务码，其它异常 HTTP 500 + 固定消息"服务内部错误，请联系管理员查看服务日志。"

> ⚠️ **鉴权当前默认关闭**：`appsettings.json` 中 `Dahua:ApiAuth:Enabled=false`（所有 `/api` 匿名可访问）。
> 生产环境务必置为 `true`，详见 [2. 认证鉴权](#2-认证鉴权)。

## 2. 认证鉴权

采用自定义 AccessToken 机制（非 ASP.NET Identity），由 `ApiTokenAuthMiddleware` 实现。

- `Enabled=false` 时中间件不挂载；`Enabled=true` 时先 `UseRouting()` 再挂，以便读取端点元数据 `[AllowAnonymous]`。
- Token 取用顺序（首个命中即止）：
  1. `Authorization: Bearer <token>`
  2. 自定义头 `X-Access-Token`（由 `TokenHeaderName` 指定）
  3. 查询串 `?accessToken=` / `?access_token=`（`AllowQueryToken=true` 时，供浏览器直接取图）
- 校验通过把 `ApiClient` 放入 `HttpContext.Items["ApiAuthClient"]`。
- 失败返回 **401** + `WWW-Authenticate: Bearer error="invalid_token"`。

**受保护路径**：`ProtectedPrefixes`（默认 `["/api"]`）。以下**不受保护**（均 `.AllowAnonymous()`）：

- `POST /api/auth/token`（唯一免鉴权的 `/api` 端点）
- `/health*`、`/metrics`、`/`
- Swagger UI（`/swagger`）、内置静态页面

**换 token**：`POST /api/auth/token`，client_id / client_secret 必填；`expiresInMinutes` 只能缩短不能超过服务端配置；错误凭据统一提示"client_id 或 client_secret 不正确，或客户端已停用"。凭据存储为 PBKDF2-SHA256 加盐哈希，token 本体为 32 字节随机数（库里只存 SHA-256）。

> 管理接口（`/api/auth/clients*`）只要求"持有有效 token"，**无角色区分**；源码建议仅运维保留一个 client，并在网关层限制这些路径。

主要配置项（配置节 `Dahua:ApiAuth`）：`Enabled`、`Provider`、`DatabasePath`、`TokenLifetimeMinutes`（<=0 永不过期）、`TokenHeaderName`、`AllowQueryToken`、`ProtectedPrefixes`、`ExcludePaths`、`CacheSeconds`、`SeedClientId`、`SeedClientSecret`（留空随机生成并在启动日志打印一次）。

## 3. 统一响应格式

绝大多数接口返回 `ApiResponse<T>`：

```json
{ "success": true, "code": 0, "message": null, "data": { } }
```

| 字段 | 类型 | 含义 |
|---|---|---|
| `success` | bool | 业务是否成功 |
| `code` | int | 业务码：0=成功；失败时为 HTTP 状态码或业务自定义码 |
| `message` | string? | 提示信息 |
| `data` | T? | 返回数据 |

- 成功：`ApiResponse.Ok(data)` → `success=true, code=0`
- 失败：`ApiResponse.Fail(code, message, data)` → `success=false`

**不走 ApiResponse 包装的端点**（直接返回结果）：

- `GET /api/config-seed/sql`：纯文本 SQL 脚本
- `GET /api/events/pictures/{fileName}`：图片文件
- `POST /api/access-control/faces/download`：`image/jpeg` 文件
- `/health*`、`/metrics`、`/`：匿名对象 / Prometheus 文本

## 4. 接口清单

> 标记说明：**异步** = 入队即返回 `EnqueueTaskResult`，结果用 `GET /api/tasks/{taskId}` 查（见 [5. 异步任务模型](#5-异步任务模型)）；**同步** = 直接查设备返回结果。

### 4.1 接口鉴权 `/api/auth`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| POST | `/api/auth/token` | Body `ExchangeTokenRequest` | `ApiResponse<ApiTokenDto>` | 换 token，唯一免鉴权 |
| GET | `/api/auth/token/verify` | 无 | `ApiResponse<object>` | 校验当前 token，返回 client 信息 |
| GET | `/api/auth/clients` | 无 | `ApiResponse<IReadOnlyList<ApiClientDto>>` | 调用方列表（不含密钥） |
| GET | `/api/auth/clients/{clientId}` | Path `clientId` | `ApiResponse<ApiClientDto>` | 单个调用方（含最近来源 IP） |
| POST | `/api/auth/clients` | Body `CreateApiClientRequest` | `ApiResponse<ApiClientSecretDto>` | 新建调用方（密钥明文只返回一次） |
| PUT | `/api/auth/clients/{clientId}` | Path + Body `UpdateApiClientRequest` | `ApiResponse<ApiClientSecretDto>` | 修改调用方 |
| DELETE | `/api/auth/clients/{clientId}` | Path | `ApiResponse<object?>` | 删除调用方并吊销 token |
| POST | `/api/auth/clients/{clientId}/secret` | Path | `ApiResponse<ApiClientSecretDto>` | 重置 secret（旧密钥失效，已签发 token 不受影响） |
| POST | `/api/auth/clients/{clientId}/token` | Path + Query `int? expiresInMinutes` | `ApiResponse<ApiTokenDto>` | 管理员直接签发 token（<=0 用默认） |
| DELETE | `/api/auth/clients/{clientId}/token` | Path | `ApiResponse<object?>` | 吊销当前 token |
| GET | `/api/auth/access-logs` | Query `clientId?, ip?, from?, to?, pageIndex=1, pageSize=50` | `ApiResponse<ApiClientAccessLogPageDto>` | 访问日志分页 |
| GET | `/api/auth/clients/{clientId}/access-logs` | Path + Query `ip?, from?, to?, pageIndex=1, pageSize=50` | 同上 | 某客户端访问日志 |
| GET | `/api/auth/access-ips` | Query `clientId?, from?, to?, limit=200` | `ApiResponse<IReadOnlyList<ApiClientAccessIpDto>>` | 按 IP 汇总 |

`ApiTokenDto` 关键字段：`accessToken`（明文只此返回）、`tokenType`="Bearer"、"clientId"、"name"、"expiresIn"（秒，null 永不过期）、"expiresAt"、"issuedAt"、"usage"。

### 4.2 设备管理 `/api/devices`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| GET | `/api/devices` | Query `bool onlineOnly=true` | `ApiResponse<DeviceListModel>` | 在线设备列表 |
| GET | `/api/devices/{deviceSn}` | Path | `ApiResponse<DeviceItemModel>` | 设备详情（不在池返回 404） |
| GET | `/api/devices/sdk` | 无 | `ApiResponse<SdkStatusModel>` | SDK 状态 |
| POST | `/api/devices/listen` | 无 | `ApiResponse<SdkStatusModel>` | 重启设备注册监听（失败抛 502） |
| POST | `/api/devices/{deviceSn}/init` | Path | `ApiResponse<EnqueueTaskResult>` | **异步** 全量初始化 |
| POST | `/api/devices/{deviceSn}/sync` | Path | `ApiResponse<TaskResultData>` | 手动同步 |
| DELETE | `/api/devices/{deviceSn}/session` | Path | `ApiResponse<object?>` | 强制设备下线 |

`DeviceListModel`：`count` + `items: DeviceItemModel[]`；`DeviceItemModel`：`deviceSn`、`ip`、`port`、`online`、`linkTime?`、`adminId?`、`adminName?`。
`SdkStatusModel`：`initialized`、`listenHandle`、`listenAddress`、`listenPort`、`onlineDevices`、`devices: string[]`、`uptimeSeconds`。

### 4.3 人员下发 `/api/access-control/persons`

> 公共入参 `DeviceScopedRequest`：`deviceSn`（必填）、`personType`（必填，平台码 01/02/03 → 设备前缀 10/20/30）、`personId`（>0）。

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| POST | `/api/access-control/persons/issue` | Body `IssuePersonRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 下发人员 |
| POST | `/api/access-control/persons/delete` | Body `DeletePersonRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 删除人员 |
| POST | `/api/access-control/persons/get` | Body `QueryPersonRequest` | `ApiResponse<PersonInfoModel>` | 同步查人员（不存在抛 404） |
| POST | `/api/access-control/persons/search` | Body `QueryPersonListRequest` | `ApiResponse<PersonListResult>` | 分页检索人员 |
| POST | `/api/access-control/persons/batch` | Body `PersonBatchIssueRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 批量下发 |
| POST | `/api/access-control/persons/permission` | Body `SetPersonPermissionRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 修改门权限 |

`IssuePersonRequest` 在基类上追加：`personName`、`sex`（true 男/false 女）、`door`（门号，0-63）、`nTimeSectionNo?`（开门时段索引数组，最多 32 个、每项 0-63）、`code?`（幼儿编号）、`classId`。`door` 与 `nTimeSectionNo` 至少传一个，同时传时以 `nTimeSectionNo` 为准；设备下发写入 `nTimeSectionNo[0..N-1]`（对应门号列表）。
`PersonBatchIssueRequest`：`deviceSn`、`personType`、`items: PersonBatchItem[]`（≥1）；`PersonBatchItem`：`personId`、`personName`、`sex?`、`door`、`nTimeSectionNo?`、`code?`、`classId`（`door` 与 `nTimeSectionNo` 至少传一个）。
`SetPersonPermissionRequest`：追加 `personName?`、`doors: int[]`（≥1）、`timeSections?`、`specialDays?`、`firstEnterDoors?`、`validBeginTime?`、`validEndTime?`。

`POST /persons/search` 说明：无过滤走设备侧真分页；有过滤（keyword / employeeNos / personType）按 `maxScanCount`（默认 1000，上限 5000）扫描内存过滤，结果可能截断，看 `truncated` 字段。

### 4.4 卡下发 `/api/access-control/cards`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| POST | `/api/access-control/cards/issue` | Body `IssueCardRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 下发卡 |
| POST | `/api/access-control/cards/batch` | Body `CardBatchIssueRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 批量下发 |
| POST | `/api/access-control/cards/delete` | Body `DeleteCardRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 删除卡 |
| POST | `/api/access-control/cards/get` | Body `QueryCardRequest` | `ApiResponse<CardInfoModel>` | 同步查单卡（不存在抛 404） |
| POST | `/api/access-control/cards/list` | Body `DeviceQueryRequest` | `ApiResponse<CardListResult>` | 同步列出全部卡 |

`IssueCardRequest` 追加 `cardId`（必填）；`DeleteCardRequest`：`deviceSn`、`cardId`；`QueryCardRequest`：`deviceSn`、`cardId`；`DeviceQueryRequest`：`deviceSn`、`take`（默认 200，上限 1000）。`CardBatchItem`：`personId`、`cardId`。

`CardInfoModel` 关键字段：`deviceSn`、`deviceCardNo`（8 字节反序 16 进制）、`cardNo?`、`userId`、`cardType`、`status`、`exists`、`createTime?`、`error?`。

### 4.5 人脸下发 `/api/access-control/faces`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| POST | `/api/access-control/faces/issue` | Body `IssueFaceRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 下发人脸 |
| POST | `/api/access-control/faces/batch` | Body `FaceBatchIssueRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 批量下发 |
| POST | `/api/access-control/faces/delete` | Body `DeleteFaceRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 删除人脸 |
| POST | `/api/access-control/faces/get` | Body `QueryPersonRequest` | `ApiResponse<FaceInfoModel>` | 同步查人脸 |
| POST | `/api/access-control/faces/download` | Body `QueryPersonRequest` | `IActionResult`（`image/jpeg`） | 下载人脸照片（文件名 `{szUserId}.jpg`；无数据 404 JSON，参数/设备失败 400 JSON） |

`IssueFaceRequest` 追加 `photoUrl`（必填，外网可访问）。`FaceBatchItem`：`personId`、`photoUrl`。`FaceInfoModel`：`deviceSn`、`userId`、`exists`、`photoCount`、`photoSizes: int[]`、`error?`。

### 4.6 门禁 `/api/access-control/doors`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| PUT | `/api/access-control/doors/{doorNo:int}/open` | Path `doorNo` + Query `deviceSn?` | `ApiResponse<object>` | 远程开门 |
| PUT | `/api/access-control/doors/{doorNo:int}/close` | 同上 | `ApiResponse<object>` | 关门 |
| PUT | `/api/access-control/doors/{doorNo:int}/state` | Path + Query `deviceSn?, state?`（normal/alwaysOpen/alwaysClose） | `ApiResponse<object>` | 设置门状态 |
| GET | `/api/access-control/doors/{doorNo:int}/status` | Path + Query `deviceSn?` | `ApiResponse<object>` | 读门状态（OPEN/CLOSE/BREAK/UNKNOWN） |
| PUT | `/api/access-control/doors/config` | Body `SetDoorTimeRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 设置时段/计划 |
| GET | `/api/access-control/doors/config` | Query `deviceSn?` | `ApiResponse<DeviceInfoModel>` | 读取门配置 |

`SetDoorTimeRequest`：`deviceSn`、`groupId`（1-255）、`method`（1 新增/2 修改/3 删除，默认 1）、`name`、`fromTime1..toTime4`（HH:mm:ss）、`timePeriods: TimePeriod[]?`、`holidayGroupDatas: HolidayGroupData[]?`。

### 4.7 时间计划 `/api/access-control/plan-templates`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| GET | `/api/access-control/plan-templates/week` | Query `deviceSn, index=0` | `ApiResponse<WeekScheduleModel>` | 读周计划 |
| POST | `/api/access-control/plan-templates/week` | Body `SetWeekScheduleRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 设置周计划 |
| GET | `/api/access-control/plan-templates/holiday` | Query `deviceSn, groupIndex=0, planIndex=0` | `ApiResponse<HolidayConfigModel>` | 读假日计划 |
| POST | `/api/access-control/plan-templates/holiday` | Body `SetHolidayRequest` | `ApiResponse<EnqueueTaskResult>` | **异步** 设置假日计划 |
| POST | `/api/access-control/plan-templates/presets/{preset}` | Path `preset`（workday/always-open/holiday）+ Query `deviceSn?, index=0, groupIndex=0, planIndex=0, from?, to?, name?, doors[]?` | `ApiResponse<EnqueueTaskResult>` | **异步** 预设模板（holiday 必须给 from/to） |

索引/条数约束（`ScheduleLimits`）：周计划 7 天、每天最多 4 段（扩展 6）、每组假日最多 16 天、每个计划最多 6 段 / 64 门、索引上限 127。

### 4.8 考勤记录 `/api/access-control/events`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| POST | `/api/access-control/events/search` | Body `QueryAttendanceRequest` | `ApiResponse<AttendanceQueryResult>` | 查询设备门禁(考勤)历史记录（只读） |

`QueryAttendanceRequest`：`deviceSn`、`startTime`、`endTime`（`endTime<=startTime` 抛 400，设备失败抛 502）。`AttendanceQueryResult`：`deviceSn`、`startTime`、`endTime`、`count`、`records: Events[]`。

### 4.9 门禁事件 `/api/events`

> 多数接口先调用 `EnsureStoreReady()`：事件库未启用或未就绪抛 503。

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| GET | `/api/events/status` | 无 | `ApiResponse<AcsEventPipelineStatus>` | 管道状态（库/队列/抓拍） |
| GET | `/api/events` | Query `AcsEventQuery` | `ApiResponse<AcsEventQueryResult>` | 事件库分页查询 |
| GET | `/api/events/{id:long}` | Path + Query `includePayload=true` | `ApiResponse<AcsEventRecordDto>` | 事件详情（不存在 404） |
| GET | `/api/events/facets` | Query `limit=50` | `ApiResponse<AcsEventFacets>` | 各维度计数 |
| POST | `/api/events/manual` | Body `JsonElement`（对象或对象数组）+ Query `directToStore=false` | `ApiResponse<AcsManualEventResult>` | 手工补录（默认走队列，`directToStore=true` 直入库应急） |
| POST | `/api/events/reconcile` | Query `from?, to?, maxPages?, deviceId[]?` | `ApiResponse<AcsReconcileResult>` | 历史对账补漏（禁用抛 503，区间非法 400） |
| GET | `/api/events/type-dictionary` | 无 | `ApiResponse<object>` | 事件类型字典 |
| POST | `/api/events/replay-spool` | Query `days?`（默认 2） | `ApiResponse<object>` | 重放 spool 落盘事件 |
| GET | `/api/events/pictures/{fileName}` | Path（仅纯文件名，防目录穿越） | 图片文件 | 取抓拍图（404 或 `image/jpeg|png|bmp|gif`） |

`AcsEventQuery`（GET `/api/events` 查询模型）：`deviceId?`、`channelId?`、`openMethod?`、`direction?`、`status?`、`errorCode?`、`major?`、`minor?`、`eventType?`、`source?`、`userId?`、`cardNo?`、`from?`、`to?`、`keyword?`、`limit`(默认100,1-1000)、`offset`、`includePayload`(默认true)、`orderAscending`。

`AcsEventPipelineStatus` 结构见 [6. DTO 字段参考](#6-dto-字段参考)；事件字段映射/去重规则见 [event-type-map.md](event-type-map.md)，投递链路见 [event-ingest.md](event-ingest.md)。

### 4.10 任务 `/api/tasks`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| GET | `/api/tasks/{taskId}` | Path | `ApiResponse<DeviceTask>` | 任务详情（不存在 404） |
| GET | `/api/tasks` | Query `deviceSn?, status?, taskType?, take=50` | `ApiResponse<TaskListResult>` | 任务列表 |
| GET | `/api/tasks/page` | Query `pageIndex=1, pageSize=50, deviceSn?, status?, taskType?` | `ApiResponse<DeviceTaskPageResult>` | 任务分页 |
| GET | `/api/tasks/stats` | 无 | `ApiResponse<TaskStatisticsModel>` | 任务统计 |
| POST | `/api/tasks/{taskId}/retry` | Path | `ApiResponse<object?>` | 重试（仅 Failed/Canceled） |
| DELETE | `/api/tasks/{taskId}` | Path | `ApiResponse<object?>` | 取消（仅 Pending） |
| POST | `/api/tasks/receipts/retry` | Query `take=500` | `ApiResponse<ReceiptRetryResult>` | 重发 KR 平台回执（队列模式） |

`TaskStatisticsModel` 关键字段：`total`、`pending`、`running`、`succeeded`、`failed`、`canceled`、`maxRetained`。
队列模式回执排障见 [queue-mode.md](queue-mode.md)。

### 4.11 系统 `/api/system`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| GET | `/api/system/sdk` | 无 | `ApiResponse<object>` | 聚合 SDK/事件库/队列/任务库/设备交互统计/能力 |

### 4.12 配置种子 `/api/config-seed`

| 方法 | 路由 | 入参 | 返回 | 用途 |
|---|---|---|---|---|
| GET | `/api/config-seed/sql` | Query `baseUrl?, serviceCode[]?, environment?` | `text/plain; charset=utf-8` | 导出 `RemoteServiceConfig`/`ApiUrlConfig` 的 SQL Server INSERT 脚本 |

`environment` 仅允许 `DEV` / `TEST` / `UAT` / `PROD`，否则 400。此接口直接返回纯文本，不走 `ApiResponse`。

### 4.13 健康检查与监控

均 `.AllowAnonymous()`，不走 `ApiResponse`。

| 方法 | 路由 | 返回 | 用途 |
|---|---|---|---|
| GET | `/health/live` | `{status:"alive", uptimeSeconds, utc}` | 存活探针，恒定 200，不做 IO |
| GET | `/health/ready` | `{status:"ready"\|"not-ready", sdk, eventStore, apiAuth, utc}`，就绪 200 / 否则 503 | 就绪探针（SDK 已初始化 + 事件库表就绪 + 启用时鉴权库就绪） |
| GET | `/health` | `{status:"healthy"\|"degraded", onlineDevices, devices, sdk, eventStore, queue, taskStore, deviceOps, utc}` | 综合健康 |
| GET | `/metrics` | Prometheus 文本（`text/plain; version=0.0.4; charset=utf-8`） | 监控指标 |
| GET | `/` | `{Service:"DahuaMachineDocking.WebApi", Status:"Running", Time}` | 根路径存活性 |

Prometheus 指标族：`dahua_devices_online`、`dahua_device_ops_total/failed/slow_total`、`dahua_device_ops_errors{code=}`、`dahua_tasks{status=}`、`dahua_events_rows/inserted/duplicates/failed`、`dahua_event_queue{stage=}`、`dahua_event_queue_ready`。

## 5. 异步任务模型

人员 / 卡 / 人脸 / 门禁计划 / 设备初始化等下发接口**入队即返回**，不阻塞等待设备：

```json
{
  "success": true, "code": 0, "message": null,
  "data": {
    "taskId": "8f1c0c1e-...",
    "deviceSn": "188",
    "taskType": "personIssue",
    "status": "pending",
    "detailUrl": "/api/tasks/8f1c0c1e-..."
  }
}
```

- 用 `GET /api/tasks/{taskId}` 轮询结果；`status` 取值 `pending` / `running` / `succeeded` / `failed` / `canceled`。
- 设备离线不再立即失败，按 `maxAttempts`（默认 3）退避重试，超限置 `failed`；`nextAttemptAt` 给出下次时间。
- `DELETE /api/tasks/{taskId}` 取消 `pending` 任务。
- 任务类型 `DeviceTaskType`：`PersonIssue` / `PersonDelete` / `CardIssue` / `CardDelete` / `FaceIssue` / `FaceDelete` / `DoorSetTime` / `WeekScheduleSet` / `HolidaySet` / `PersonPermission` / `DeviceInit` / `PersonBatch` / `CardBatch` / `FaceBatch` / `PlatformPersonSync` / `PlatformAuthPersonSync` / `PlatformDoorSync` / `PlatformLeaveSync`。

> 队列模式（`Platform:KrSetting:QueueMode:Enabled=true`）下，KR 平台回执元数据独立落在 `KrPlatformReceipts` 表（`Platform:KrSetting:ReceiptStore` 指定的独立库），不在 `DeviceTask` 响应中返回，详见 [queue-mode.md](queue-mode.md)。

## 6. DTO 字段参考

### 6.1 门禁事件管道状态 `AcsEventPipelineStatus`

```json
{
  "store": { "enabled": true, "provider": "Sqlite", "tableName": "AcsEvents", "schemaReady": true,
             "inserted": 0, "duplicates": 0, "failed": 0, "totalRows": 0, ... },
  "queue": { "provider": "None", "ready": true, "queueName": "dahua-events",
             "published": 0, "consumed": 0, "forwarded": 0, "forwardSkipped": 0, ... },
  "snapIngest": { "totalReceived": 0, "accessControlEvents": 0, "stageFailed": 0,
                  "buffered": 0, "lastEventAt": null }
}
```

- `store`（`AcsEventStoreStatistics`）：`enabled`、`provider`、`tableName`、`schemaReady`、`schemaError?`、`inserted` / `duplicates` / `failed`（long）、`totalRows?`、`lastStoredAt?`、`lastError?`、`lastErrorAt?`。
- `queue`（`AcsEventQueueStatus?`）：`provider`、`ready`、`queueName`、`lastError?`、`lastErrorAt?`，计数器 `published` / `publishFailed` / `consumed` / `consumeFailed` / `forwarded` / `forwardSkipped` / `forwardDuplicates` / `forwardFailed` / `deadLettered` / `spooled` / `replayed`。
- `snapIngest`（`SnapEventIngestStatus?`）：`totalReceived`、`accessControlEvents`、`stageFailed`、`buffered`、`lastEventAt?`（字段名为兼容既有调用方保留，含义见 [event-ingest.md](event-ingest.md)）。

### 6.2 事件记录 `AcsEventRecordDto`（节选）

分组字段：

- 设备原始：`channelId`、`channelName?`、`pts`、`utcTime?`、`realUtcTime?`、`deviceEventId`、`direction`、`directionName?`、`status` + `statusName`（成功/失败）、`cardType`、`openMethod`、`openMethodName?`、`cardNo?`、`readerId?`、`userId?`、`snapUrl?`、`errorCode`、`errorMessage?`、`punchingRecNo`、`pictureCount`、`imageIndex`、`snapFlagMask`、`attendanceState`。
- 平台：`major`、`majorName?`、`minor`、`minorName?`、`eventSerialNo?`、`eventType?`、`eventTypeName?`、`eventTime`、`receivedAt`、`storedAt`、`pictureUrl?`、`pictures: string[]?`、`pictureUrls: string[]?`、`payload?`、`forwardPayload?`、`deliveryAttempts`。

字段映射与去重见 [event-type-map.md](event-type-map.md)。

### 6.3 手工补录 `AcsManualEventRequest`

`deviceId`（必填）、`eventTime?`、`userId?`、`cardNo?`、`channelId?`、`openMethod?`、`status?`、`errorCode?`、`major?`、`minor?`、`eventType?`、`payload?`、`forwardPayload?`、`pictureFileName?`、`force`（bool，允许写重复行）。

### 6.4 分页结果

- `AcsEventQueryResult`：`total`（long）、`count`（int）、`items: AcsEventRecordDto[]`
- `DeviceTaskPageResult`：`total`（long）、`pageIndex`、`pageSize`、`items: DeviceTask[]`
- `TaskListResult`：`count`、`items: DeviceTask[]`
- `ApiClientAccessLogPageDto`：`total`、`pageIndex`、`pageSize`、`items: ApiClientAccessLogDto[]`

## 7. 错误语义

| 场景 | HTTP | `code` | 说明 |
|---|---|---|---|
| 成功 | 200 | 0 | `success=true` |
| 参数/前置条件错误 | 400 | 400 | 如时间区间非法、批量条数不足 |
| 资源不存在 | 404 | 404 | 如设备/任务/事件/人员不存在 |
| 鉴权失败 | 401 | 401 | 无效 token，带 `WWW-Authenticate` |
| 设备侧失败（SDK/设备拒绝） | 502 | 对应错误码 | |
| 事件库未就绪 | 503 | 503 | 事件库未启用或表未就绪 |
| 业务异常 `DahuaApiException` | 自带 `statusCode` | 自带 `code` | |
| 未知异常 | 500 | 500 | 消息固定"服务内部错误，请联系管理员查看服务日志。" |

---

**相关文档**：[README.md](../README.md) · [架构设计](architecture.md) · [API 迁移说明](api-migration.md) · [队列模式](queue-mode.md) · [抓拍事件投递](event-ingest.md) · [报警转发](alarm-forward.md) · [事件字段映射](event-type-map.md) · [部署说明](../部署说明.md)
