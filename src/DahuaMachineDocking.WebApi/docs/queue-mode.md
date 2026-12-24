# 队列模式（人员 / 门禁 / 请假走任务队列）

## 一、是什么

改造前，`Customize/SyncInformation`（普通同步）与 `Customize/SyncAuthRuleInformation`（认证规则）
在**定时任务线程里**逐条直调大华 SDK，下发完立刻回传平台。设备慢、掉线、批量大时，一轮同步会被
拖住，失败也无法重试。

开启队列模式后改为：

```
拉平台增量  →  逐条入队（DeviceTasks 表）  →  后台消费者异步下发设备  →  整批结束后统一回执平台
  定时任务           立刻返回                     DeviceTaskWorker              KrPlatformReceiptJob
```

- **入队成功即视为受理**，同步线程不再调 SDK、也不再立即回传成功；
- **入队失败仍然立即回传失败**（平台可重试），不会因为队列异常而卡住；
- 任务库复用现有 `DeviceTasks`（Sqlite / MySql / SqlServer），不新增第二套队列与执行器；
- 设备侧报文与参数**完全不变**：执行时调用的仍是 `SyncInformation` / `SyncAuthRuleInformation`
  里原有的静态方法，只是改由后台任务线程调用（`IDeviceOperations` 内的会话串行 / 超时 / 错误分类同样生效）。

## 二、开关

`appsettings.json`：

```jsonc
"QueueMode": {  // 位于 Platform:KrSetting 节下
  "Enabled": false,              // 总开关：默认关闭 = 改造前的直发行为
  "ReceiptTimeoutMinutes": 60,   // 整批超过该时长仍未结束，按当前结果回执（未结束按失败算）
  "ReceiptBatchSize": 500,       // 单轮回执最多处理的任务条数
  "ReceiptRetrySeconds": 60,     // 回执失败重试间隔基数（秒），第 N 次重试前等待 N×该值
  "ReceiptMaxAttempts": 5        // 回执最大尝试次数，超限置 Failed 并留日志
},
"Crontab": {  // 位于 Platform:KrSetting 节下
  "PlatformReceipt": "*/1 * * * *"  // 回执任务周期（仅 Enabled=true 时注册）
}
```

**回退**：把 `Platform:KrSetting:QueueMode:Enabled` 改回 `false` 并重启即可，无需改代码；已入队未执行的任务仍会照常执行完
（任务库里的数据不会丢），只是不再有新任务入队、回执任务也不再注册。
此时尚未回执的批次会在任务表里留着 `ReceiptState=Pending`——如需收尾，可临时把开关打开跑一轮，
或调 `POST /api/tasks/receipts/retry` 重发（详见「运维接口」）。

## 三、回执通道与报文

每个任务带 `ReceiptChannel`（通道）+ `ReceiptBatchId`（一轮同步 = 一个批次）+ `ReceiptMetaJson`（平台侧 ID 等）。
`KrPlatformReceiptJob` 按批次判断"整批是否都已结束"，再用与直发模式**相同的接口与报文结构**回传：

| 通道 | 触发场景 | 平台接口（`Settings` 节） | 报文 |
|---|---|---|---|
| `PersonNormal` | 普通同步 · 人员 | `ReturnDataUrl` / `ReturnErrorUrl` | 成功：`?DataId=1,2,3&DataType=3`；失败：`returnErrorModel` 列表 |
| `PersonAuthRule` | 认证规则 · 人员 | `SyncPersonData` | `List<PutSyncPersonData>`（含人员/卡/人脸三段结果） |
| `DoorNormal` | 普通同步 · 门禁 | `DoorUpdateDataUrl` | `PutDoorUpdateData`（SuccessDataIds + FailureData） |
| `DoorAuthRule` | 认证规则 · 门禁 | `SyncDoorData` | `List<PutSyncDoorData>` |
| `LeaveNormalSync` | 普通同步 · 请假 | `UpdateLeave` | 成功 id（Guid）列表 |
| `LeaveNormalReset` | 普通同步 · 请假恢复 | `UpdateReset` | 成功 id（Guid）列表 |
| `LeaveAuthRule` | 认证规则 · 请假 | `AuthRuleUpdateLeaveUrl` | `List<PutSyncLeaveData>`（State 2/3） |

任务表回执字段：

| 字段 | 含义 |
|---|---|
| `ReceiptState` | `null` = 不参与回执（接口直调任务）；`Pending` = 待回执；`Sent` = 已回执；`Failed` = 重试用尽 |
| `ReceiptBatchId` | 批次号，同一轮平台拉取的任务共用 |
| `ReceiptChannel` | 上表的通道名 |
| `ReceiptMetaJson` | 平台侧 `DataId` / `PlatformId` / `ReturnDataType` / `SourceId_List` 等 |
| `ReceiptAttempts` | 回执尝试次数 |
| `ReceiptNextAttemptAt` | 下次允许回执时间（退避 / 等待下一轮扫描） |

## 四、与参考实现（ISUPSDK isup_person_queue.db）的差异

| 参考项目 | 本项目 |
|---|---|
| 独立队列库 `isup_person_queue.db` + `PersonOperationQueue` | 复用 `DeviceTasks` 表（`DeviceTaskQueue`），不新增第二套队列 |
| 定时任务 → **HTTP 调本服务控制器**入队 `AcsTask` | 进程内直接 `DeviceTaskQueue.EnqueueAsync`，省一次 HTTP 与鉴权 |
| 需要 `PersonOperationQueueStartup` 延迟初始化 + `Disable()` 兜底 | 入队封装在启动建库时注入静态访问点，失败按"关闭"处理（回到直发行为） |
| `PersonOperationResultCronJob` 轮询 `/api/tasks/{id}` | `KrPlatformReceiptJob` 直接查任务表批次 |
| `PersonDeleteVerifyCronJob` 删除兜底 | 未移植（需要设备人员枚举能力，见下） |

取舍说明：进程内队列更简单可靠，但**不支持多实例横向扩展**（多实例部署时各跑各的队列）。
若将来要多实例，可改回参考项目的"HTTP 自调用"方式。

## 五、排障

1. **任务是否入队**：`GET /api/tasks?deviceSn=xxx` 或直接查任务表 `Source='platform-sync'`。
2. **任务是否执行**：日志里 `任务 {taskId}（PlatformPersonSync，设备 xxx）执行成功/失败`。
3. **回执是否发出**：日志 `平台回执已发送：设备 xxx 通道 xxx 共 N 条`；
   失败时看 `平台回执失败，N 秒后重试：...`，重试用尽会记 `平台回执失败（已达最大尝试次数 N）`。
4. **回执一直不发**：
   - 批次里还有任务没结束（设备离线重试中）→ 到 `ReceiptTimeoutMinutes` 会按当前结果回执；
   - `ReceiptState=Failed` → 确认平台接口可达后，调 `POST /api/tasks/receipts/retry` 重置为待回执，
     下一轮回执任务会重发（也可直接改库：`ReceiptState` 改回 `Pending`、`ReceiptNextAttemptAt` 置空）。
5. **常见差异点**：
   - 普通同步人员成功回执按 `DataId` 列表回传（`DataType` 学生 3 / 家长 4 / 职工 8），与直发模式一致；
   - 认证规则人员/门禁/请假的失败项会以 `State=2` 回传（直发模式下部分失败项不回传），
     这样平台能感知失败并可重试。

## 六、运维接口

| 接口 | 用途 |
|---|---|
| `GET /api/tasks/stats` | 任务统计，含 `receiptPending`（待回执积压）/ `receiptFailed`（回执失败待处理） |
| `GET /api/tasks?deviceSn=xxx` | 按设备查任务，返回体自带 `receiptState` / `receiptBatchId` / `receiptChannel` / `receiptAttempts` |
| `POST /api/tasks/receipts/retry?take=500` | 把 `ReceiptState=Failed` 的任务重置为待回执，回执任务下一轮会重发（平台恢复后的人工补救） |

**任务老化不会吃掉待回执任务**：`DeviceTaskQueue` 的保留天数 / 条数上限清理都会排除
`ReceiptState=Pending` 的记录，避免批次回执缺项（`Failed` 属于终态，正常参与清理）。
