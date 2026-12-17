# 抓拍事件投递链路（回调 → 队列 → 入库 + 转发）

> 原「抓拍事件暂存与派发（SnapPending）」已移除：`SnapPendingEvents` 暂存表、
> `SnapPendingStore` / `SnapPendingDispatchService` / `Dahua:SnapPending` 配置节全部删除。
> 现在 SDK 回调只入**内存队列**，后台线程直接投递事件管道，不再落任何暂存表。

## 一、链路总览

```
SDK 回调线程（零 IO）
OnAnalyzerData（ACCESS_CTL）
  └─ SnapEventIngestService.Ingest(machineSn, info, pic)      ← 计数 + 内存 Channel（TryWrite）

SnapEventDispatchWorker（后台线程）
  └─ SnapEventDispatcher.Dispatch(machineSn, info, pic)
       ├─ 抓拍图落最终目录 {PicturePath}\{sn}\{yyyyMMdd}\{eventId}.jpg（失败只警告，按无图事件继续）
       ├─ 组装 Events（下游报文，字段与改造前完全一致）
       ├─ 原始报文 = NET_DEV_EVENT_ACCESS_CTL_INFO 结构体快照 JSON（→ Payload）
       └─ AcsEventPublisher.Publish(AcsEventEnvelope)  ← 内存缓冲 + 满/失败落 Spool
            └─ AcsEventPublishWorker → 事件队列（MSMQ / RabbitMQ / InMemory）
                 └─ AcsEventQueueConsumerService
                      ├─ AcsEventStore.AddBatchAsync      入库（DedupHash 唯一索引幂等）
                      └─ AcsAlarmForwardService           转发下游（只转发本次真正新增的事件）
```

对齐参考实现（ISUP `IsupAmsService.OnAlarmReceived → Ingest`）的点：
**回调里不组装报文、不做文件/数据库 IO、异常只记警告不向 SDK 冒泡**；
区别：参考项目用内存环形缓冲（它没有事件库），本项目把缓冲放在 `Channel`，落库交给队列消费者 + 事件库。

## 二、回调入口

```
OnAnalyzerData（SDK 回调线程，只做内存操作）
  ├─ 事件类型校验（ACCESS_CTL）
  ├─ PtrToStructure<NET_DEV_EVENT_ACCESS_CTL_INFO> + 拷贝图片缓冲
  ├─ 设备归属：只按登录句柄反查（dwUser = RealLoadPicture 的 loginID），反查不到记 Warn 丢弃
  └─ _snapIngest.Ingest(machineSn, info, pic)      ← 计数 + 写入内存 Channel（TryWrite）
```

`GET /api/events/status` 的 `snapIngest` 字段即这条入口的运行状态（字段名保持不变以兼容既有调用方）：

```json
{"stagingEnabled":false,"totalReceived":0,"accessControlEvents":0,"stageFailed":0,"fallbackDispatched":0,"buffered":0,"lastEventAt":null}
```

| 字段 | 含义 |
|---|---|
| `stagingEnabled` | 原「是否启用暂存模式」，暂存表删除后恒为 `false` |
| `totalReceived` / `accessControlEvents` | 回调收到的门禁事件数（两者当前一致，预留分类计数） |
| `stageFailed` | 后台投递（落图 / 组装 / 入队）失败次数 |
| `fallbackDispatched` | 原「同步兜底次数」，不再回退同步处理，恒为 `0` |
| `buffered` | 内存队列中等待后台投递的条数 |
| `lastEventAt` | 最近一次收到事件的时间 |

## 三、原始报文（`Payload`）口径

事件库 `Payload` 列保存**设备侧原始报文**，`ForwardPayload` 列保存转发给下游的 `Events` JSON（两者互不影响）：

| 通道（`Source`） | `Payload` 内容 | 采集位置 |
|---|---|---|
| `Sdk`（实时回调） | `NET_DEV_EVENT_ACCESS_CTL_INFO` 全字段快照 JSON（`SnapEventRawInfo`） | `Services/EventPipeline/SnapEventDispatcher.cs` |
| `Reconcile`（门禁刷卡记录对账） | 设备查询返回的 `NET_RECORDSET_ACCESS_CTL_CARDREC` 快照 JSON（`DoorRecordRawInfo`） | `Distribute/QueryDoorRecord.cs` |
| `Reconcile`（报警记录对账） | 设备查询返回的报警记录 `AlarmRecordInfo` JSON | `Services/EventPipeline/AcsEventReconcileService.cs` |
| `Manual`（手工补录） | 请求里的 `payload`（留空时由服务端按请求生成） | `Services/EventPipeline/AcsEventEnvelope.cs` |

结构体快照**不落库**的字段：`szPwd`（开门密码）、`byReserved` / `bReserved1`（对齐字节），
以及与门禁业务无关的大嵌套（`stuObject` / `stuFileInfo` / `stuImageInfo` / `stuCustomWorkerInfo` /
`stuManTemperatureInfo` / `stuCompanionInfo` / `stuTestResult`）。

报文序列化统一走 `AcsEventRecordFactory.SerializeRaw`（camelCase、忽略 null，非 ASCII 字符按 JSON 默认转义为 `\uXXXX`），
与手工补录通道的 `payload` 风格一致；下游报文 `ForwardPayload`（`Events` JSON）仍是原来那套序列化，格式未变。

`Payload` 的落库策略由事件库配置控制：
`Dahua:EventStore:StorePayload=false` 时整列清空；超过 `MaxPayloadBytes`（默认 256KB）时截断并置 `PayloadTruncated=true`。

## 四、失败与兜底

1. **回调线程永不抛异常**：`OnAnalyzerData` 内部 try/catch，只记 Warn。
2. **图片落盘失败不丢事件**：`SnapEventDispatcher` 单独 try/catch 保存抓拍图，失败只记警告，
   事件按"无图事件"照常入库与转发（`ExtEventPicture` / `ExtEventPictureURL` 为空）。
3. **事件不丢**：`AcsEventPublisher` 内存缓冲满或队列不可用时，信封落 `AcsEventSpool`
   （`…/spool/`），由投递服务 / 启动重放补偿。
4. **漏事件兜底**：历史对账（`AcsEventReconcileService`，`Dahua:EventReconcile`）定时从设备拉取记录补齐。
5. **重复事件**：三条通道共用去重键（`{设备}:{人员}:{卡号}:{yyyyMMddHHmmss}`），
   由 `AcsEvents.DedupHash` 唯一索引拦掉；只有本次真正新增的事件才转发下游。

## 五、排障

- 启动日志应出现：`抓拍事件投递已启动：回调只入内存队列，后台落图并投递事件管道（队列 → 消费者 → 入库 + 转发）`
- 看一条回调事件：`GET /api/events?limit=1` →
  `payload` 是设备结构体快照 JSON、`forwardPayload` 是下游 `Events` JSON、`source=Sdk`
- 图片落在 `{Settings:PicturePath}\{sn}\{yyyyMMdd}\{eventId}.jpg`
- 事件没入库/没转发：看 `/api/events/status` 的 `queue`（`published` / `consumed` / `spooled` / `deadLettered`）
  与 `snapIngest`（`buffered` 是否堆积、`stageFailed` 是否增长）
- 常见原因：事件库不可用（查询接口 503）、队列后端不可用（事件落 Spool）、
  `Settings:PicturePath` 不可写（图丢失但事件仍在）

> **升级提示**：老库里遗留的 `SnapPendingEvents` 表代码不再读写，可以手工删除：
> `DROP TABLE IF EXISTS SnapPendingEvents;`
> 升级前若表里还有 `Pending` 行，它们不会再被派发（需要的历史事件请依赖对账补齐）。

## 六、事件报文新增字段（失败原因）

实时回调（`Source=Sdk`）组装出的 `Events.data` 新增字段，历史对账报文保持原样（值为 null 时不输出）：

| 字段 | 说明 |
|---|---|
| `ExtEventResult` | 设备 `bStatus`：`true` 成功 / `false` 失败 |
| `ExtEventErrorCode` | 开门操作码（`nErrorCode`），`0`（没有错误）时不输出 |
| `ExtEventErrorMessage` | 操作码的中文说明，映射见 `Services/EventPipeline/AccessControlErrorCodes.cs` |
| `ExtEventOpenMethod` | 开门方式码值（大华 `emOpenMethod`：刷卡 / 人脸 / 密码 / 指纹 / 二维码 / 远程…） |
| `ExtEventOpenMethodName` | 开门方式中文说明，映射见 `Services/EventPipeline/AccessControlOpenMethods.cs` |

示例（刷卡失败：未授权）：

```json
{"ExtEventResult":false,"ExtEventErrorCode":16,"ExtEventErrorMessage":"未授权"}
```

> **推送策略**：`bStatus=false`（刷卡失败）的事件**只入库、不推送**——`AcsAlarmForwardService` 在转发前检查信封 `Result`，失败直接跳过（`forwardSkipped` 计数）；对账通道现在也带 `Result`，失败记录同样只入库；手工补录未传 `status` 时为 null，不受此限制
