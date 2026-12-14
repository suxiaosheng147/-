# 抓拍事件暂存与派发（SnapPending）

## 一、为什么

改造前，SDK 回调线程（`OnAnalyzerData`）里一步做完三件事：**图片写最终目录 → 组装 `Events` 报文 → 入队**。
回调是设备 SDK 的线程，写盘 + 组装都在里面，设备密集刷卡时容易拖慢回调甚至丢事件；
而且"设备原始事件结构体（`info`）"在组装后就不再有地方留存，事后无法核对。

现在拆成两步：

```
SDK 回调（OnAnalyzerData）                后台派发（SnapPendingDispatchService）
  ├─ 图片写「暂存目录」           ┌── 取 Status=Pending（按 Id 升序）
  ├─ info 快照 + 暂存图路径        │     ├─ 反序列化 info 快照 + 读暂存图
  └─ INSERT SnapPendingEvents ───┘     ├─ 图片落最终目录（{PicturePath}\{sn}\{yyyyMMdd}）
                                        ├─ 组装 Events → 入队（→ 入库 → 转发下游）
                                        └─ 标记 Done、删除暂存图
```

关键点：**同一行记录里的 `InfoJson` 与 `PicturePath` 就是严格配对的 `info + pic`**，
派发时从这一行还原，不会错配（不需要靠事件 ID 或时间猜测）。

## 二、回调入口（对齐参考实现 `IsupAmsService.OnAlarmReceived`）

`OnAnalyzerData` 只做"取原始事件 → 交给统一入口 `SnapEventIngestService.Ingest`"：

```
OnAnalyzerData（SDK 回调线程，只做内存操作）
  ├─ 事件类型校验（ACCESS_CTL）
  ├─ PtrToStructure<NET_DEV_EVENT_ACCESS_CTL_INFO> + 拷贝图片缓冲
  ├─ 设备归属：只按登录句柄反查（dwUser = RealLoadPicture 的 loginID），反查不到记 Warn 丢弃
  └─ _snapIngest.Ingest(machineSn, info, pic)      ← 计数 + 写入内存 Channel（TryWrite）

SnapPendingWriteService（后台线程）
  └─ Channel 取出 → await 写暂存图（异步）+ await 写暂存表
        ├─ 暂存开启：落 SnapPendingEvents（InfoJson + PicturePath 严格配对）
        ├─ 暂存关闭：直接派发（存图 + 组装 + 入队）
        └─ 失败：LogWarning + 退回同步派发（事件不丢）
```

与参考实现一致的点：**回调里不组装报文、不做文件/数据库 IO、异常只记警告不向 SDK 冒泡**；
区别：参考项目用内存环形缓冲（它没有事件库），本项目把缓冲放在 Channel、落库到 `SnapPendingEvents`（重启不丢）

`GET /api/events/status` 的 `snapIngest` 字段即这条入口的运行状态：

```json
{"stagingEnabled":true,"totalReceived":0,"accessControlEvents":0,"stageFailed":0,"fallbackDispatched":0,"buffered":0,"lastEventAt":null}
```

| 字段 | 含义 |
|---|---|
| `stagingEnabled` | 是否启用暂存模式（false = 后台写入时直接派发） |
| `totalReceived` / `accessControlEvents` | 回调收到的门禁事件数（两者当前一致，预留分类计数） |
| `stageFailed` | 暂存失败（已退回同步处理）次数 |
| `fallbackDispatched` | 同步派发兜底次数（关闭暂存或暂存失败） |
| `buffered` | 内存队列中等待后台写入的条数 |
| `lastEventAt` | 最近一次收到事件的时间 |

## 三、数据表（与事件库同库）

`SnapPendingEvents`（表名固定，不跟随 `AcsEvents` 自定义表名）：

| 列 | 说明 |
|---|---|
| `Id` | 自增主键，派发按此升序保证顺序 |
| `DeviceId` | 设备 SN |
| `InfoJson` | 事件结构体快照（`SnapEventRawInfo`：通道号 / `bStatus` / **开门操作码 `errorCode`** / 事件类型 / 卡类型 / 开门方式 / 卡号 / UserID / 设备事件 ID / **UTC 时间（`utcTime`，用于还原结构体）+ 北京时间（`localTime`，便于直接阅读）**） |
| `PicturePath` | 暂存图片相对路径（无图为 NULL） |
| `PictureBytes` | 暂存图片字节数 |
| `Status` | `Pending` / `Done` / `Failed` |
| `Attempts` / `ErrorMessage` | 派发尝试次数与最近错误 |
| `ResultPicturePath` | 派发后图片的最终落盘路径 |
| `EventsJson` | 派发后组装出的事件报文（排查用） |
| `ReceivedAt` / `DispatchedAt` | 回调收到时间 / 派发完成时间 |

> 事件库用 EF `EnsureCreated` 建表，它**不会给已存在的库补新表**，
> 所以 `SnapPendingStore.EnsureSchemaAsync()` 按 provider 手写 `CREATE TABLE IF NOT EXISTS`，
> 启动时（`EnsureDahuaEventStorageAsync`）自动补建，老库升级无需手工执行 SQL。

## 三、配置（`Dahua:SnapPending`）

```jsonc
"Dahua": {
  "SnapPending": {
    "Enabled": true,                          // false = 回到改造前：回调里直接处理
    "StagingDirectory": "./storage/snap-pending/",
    "BatchSize": 50,                          // 单次派发最多条数
    "PollIntervalMs": 2000,                   // 轮询间隔
    "MaxAttempts": 5,                         // 单条最大尝试次数，超限置 Failed
    "RetainDays": 3                           // 已处理记录与遗留暂存图保留天数（0 = 不清理）
  }
}
```

## 四、行为细节

1. **回调只做一次写文件 + 一次 INSERT**；暂存失败（磁盘不可写 / 库异常）会**退回同步处理路径**
   并记错误日志——事件不会静默丢失。
2. **图片丢了不阻断入库**：派发时暂存图不存在则按"无图事件"处理（`eventType` 为刷卡 198914），记 Warn。
3. **失败重试**：派发异常按 `MaxAttempts` 重试；超限置 `Failed` 并记 `LogHelper.Error`，不会再被取到。
4. **暂存图**：派发成功后删除；`Failed` 记录的暂存图保留（便于人工排查），由 `RetainDays` 一并清理。
5. **成功判定**：`SnapEventDispatcher.Dispatch` 返回非空（组装并入队成功）即 `Done`；
   与"下游是否真的入库/转发成功"分开统计（后者看 `/api/events/status` 的 `inserted` / `forwarded`）。

## 五、排障

```sql
-- 是否堆积
SELECT Status, COUNT(*) FROM SnapPendingEvents GROUP BY Status;
-- 最近失败原因
SELECT Id, DeviceId, Attempts, ErrorMessage, ReceivedAt FROM SnapPendingEvents
WHERE Status <> 'Done' ORDER BY Id DESC LIMIT 20;
```

- 启动日志应出现：`抓拍暂存表已就绪：SnapPendingEvents（Sqlite）`、`抓拍暂存派发已启动：间隔 2000ms…`
- `Pending` 持续增长：看派发服务是否在跑、`EventsJson` 是否有值、日志里是否有"派发失败"告警
  （常见原因：事件库/队列不可用、`Settings:PicturePath` 不可写、`MaxAttempts` 用尽）。
- 想临时回到旧行为：`Dahua:SnapPending:Enabled=false` 重启即可（不删表、不丢历史记录）。

## 七、事件报文新增字段（失败原因）

实时回调（`Source=Sdk`）组装出的 `Events.data` 新增三个字段，历史对账报文保持原样（值为 null 时不输出）：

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

失败事件入库时日志同时打印原因：`门禁事件（刷卡失败）入库：… 原因 0x10 未授权`

> **推送策略**：`bStatus=false`（刷卡失败）的事件**只入库、不推送**——`AcsAlarmForwardService` 在转发前检查信封 `Result`，失败直接跳过（`forwardSkipped` 计数）；对账 / 手工补录通道没有该字段，照常推送