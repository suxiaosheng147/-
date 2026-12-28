# 队列模式（人员 / 门禁 / 请假走任务队列）

## 一、是什么

改造前，`Customize/SyncInformation`（普通同步）与 `Customize/SyncAuthRuleInformation`（认证规则）
在**定时任务线程里**逐条直调大华 SDK，下发完立刻回传平台。设备慢、掉线、批量大时，一轮同步会被
拖住，失败也无法重试。

开启队列模式后改为：

```
拉平台增量  →  逐条入队（DeviceTasks 表 + KR 回执库）  →  后台消费者异步下发设备  →  整批结束后统一回执平台
  定时任务              立刻返回                            DeviceTaskWorker              KrPlatformReceiptJob
```

- **入队成功即视为受理**，同步线程不再调 SDK、也不再立即回传成功；
  **同一命令在回执发出前重复下发会被去重跳过**（按 KR 回执库的 `DedupKey` 唯一占位）。
- **入队失败仍然立即回传失败**（平台可重试），不会因为队列异常而卡住；
- 设备任务库复用现有 `DeviceTasks`（Sqlite / MySql / SqlServer）；**KR 平台回执元数据独立落在 KR 回执库**，
  不污染通用设备任务表，也不与 `DeviceTaskDbContext` 共用数据库；
- 设备侧报文与参数**完全不变**：执行时调用的仍是既有 `IDeviceOperations` 实现，会话串行 / 超时 / 错误分类同样生效。

## 二、开关与回执库

`appsettings.json`：

```jsonc
"Platform": {
  "KrSetting": {
    "QueueMode": {  // 位于 Platform:KrSetting 节下
      "Enabled": true,               // 总开关：默认关闭 = 改造前的直发行为
      "ReceiptTimeoutMinutes": 60,   // 整批超过该时长仍未结束，按当前结果回执（未结束按失败算）
      "ReceiptBatchSize": 500,       // 单轮回执最多处理的任务条数
      "ReceiptRetrySeconds": 60,     // 回执失败重试间隔基数（秒），第 N 次重试前等待 N×该值
      "ReceiptMaxAttempts": 5        // 回执最大尝试次数，超限置 Failed 并留日志
    },
    "ReceiptStore": {                // KR 平台回执库，独立于任务库
      "Provider": "Sqlite",          // Sqlite / MySql / SqlServer
      "DatabasePath": "./storage/kr-receipts.db"
    },
    "Crontab": {  // 位于 Platform:KrSetting 节下
      "PlatformReceipt": "*/1 * * * *"  // 回执任务周期（仅 Enabled=true 时注册）
    }
  }
}
```

**回退**：把 `Platform:KrSetting:QueueMode:Enabled` 改回 `false` 并重启即可，无需改代码；已入队未执行的任务仍会照常执行完
（任务库里的数据不会丢），只是不再有新任务入队、回执任务也不再注册。
此时尚未回执的批次会在 KR 回执库里留着 `State=Pending`——如需收尾，可临时把开关打开跑一轮，
或调 `POST /api/tasks/receipts/retry` 重发（详见「运维接口」）。

## 三、回执通道与报文

KR 回执库的 `KrPlatformReceipts` 每行登记 `Channel`（通道）+ `BatchId`（一轮同步 = 一个批次）+
`MetaJson`（平台侧 ID 等），通过 `TaskId` 关联 `DeviceTasks`。
`KrPlatformReceiptJob` 先按 `BatchId` 分组判断"整批是否都已结束"，再按 `TaskId` 从任务库取执行结果，
用与直发模式**相同的接口与报文结构**回传：

| 通道 | 触发场景 | 平台接口（`Settings` 节） | 报文 |
|---|---|---|---|
| `PersonNormal` | 普通同步 · 人员 | `ReturnDataUrl` / `ReturnErrorUrl` | 成功：`?DataId=1,2,3&DataType=3`；失败：`returnErrorModel` 列表 |
| `PersonAuthRule` | 认证规则 · 人员 | `SyncPersonData` | `List<PutSyncPersonData>`（含人员/卡/人脸三段结果） |
| `DoorNormal` | 普通同步 · 门禁 | `DoorUpdateDataUrl` | `PutDoorUpdateData`（SuccessDataIds + FailureData） |
| `DoorAuthRule` | 认证规则 · 门禁 | `SyncDoorData` | `List<PutSyncDoorData>` |
| `LeaveNormalSync` | 普通同步 · 请假 | `UpdateLeave` | 成功 id（Guid）列表 |
| `LeaveNormalReset` | 普通同步 · 请假恢复 | `UpdateReset` | 成功 id（Guid）列表 |
| `LeaveAuthRule` | 认证规则 · 请假 | `AuthRuleUpdateLeaveUrl` | `List<PutSyncLeaveData>`（State 2/3） |

KR 回执库表字段：

| 字段 | 含义 |
|---|---|
| `State` | `Pending` = 待回执；`Sent` = 已回执；`Failed` = 重试用尽 |
| `BatchId` | 批次号，同一轮平台拉取的登记共用 |
| `Channel` | 上表的通道名 |
| `DedupKey` | 在途命令去重指纹（唯一索引占位，回执终态后置空释放）；算不出指纹时留空 = 不去重 |
| `MetaJson` | 平台侧 `DataId` / `PlatformId` / `ReturnDataType` / `SourceId_List` 等 |
| `Attempts` | 回执尝试次数 |
| `NextAttemptAt` | 下次允许回执时间（退避 / 等待下一轮扫描） |

## 四、与参考实现（ISUPSDK）的差异

| 参考项目 | 本项目 |
|---|---|
| 独立队列库 `isup_person_queue.db` + `PersonOperationQueue` | 复用 `DeviceTasks` 表（`DeviceTaskQueue`），KR 回执另落独立回执库 |
| 定时任务 → **HTTP 调本服务控制器**入队 `AcsTask` | 进程内直接 `DeviceTaskQueue.EnqueueAsync`，省一次 HTTP 与鉴权 |
| 需要 `PersonOperationQueueStartup` 延迟初始化 + `Disable()` 兜底 | 入队封装在启动建库时注入静态访问点，失败按"关闭"处理（回到直发行为） |
| `PersonOperationResultCronJob` 轮询 `/api/tasks/{id}` | `KrPlatformReceiptJob` 扫描 KR 回执库并按 `TaskId` 关联任务结果 |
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
   - 日志出现 `平台命令去重跳过` → 同一命令在途未回执，属预期行为；回执发出后 `DedupKey` 释放，之后的新变更才能重新入队；
   - `State=Failed` → 确认平台接口可达后，调 `POST /api/tasks/receipts/retry` 重置为待回执，
     下一轮回执任务会重发（也可直接改 KR 回执库：`State` 改回 `Pending`、`NextAttemptAt` 置空）。
5. **常见差异点**：
   - 普通同步人员成功回执按 `DataId` 列表回传（`DataType` 学生 3 / 家长 4 / 职工 8），与直发模式一致；
   - 认证规则人员/门禁/请假的失败项会以 `State=2` 回传（直发模式下部分失败项不回传），
     这样平台能感知失败并可重试。

## 六、运维接口

| 接口 | 用途 |
|---|---|
| `GET /api/tasks/stats` | 任务统计（通用任务库） |
| `GET /api/tasks?deviceSn=xxx` | 按设备查任务（通用任务库） |
| `POST /api/tasks/receipts/retry?take=500` | 把 KR 回执库 `State=Failed` 的记录重置为待回执，回执任务下一轮会重发（平台恢复后的人工补救） |

**任务老化不会吃掉待回执登记**：`DeviceTasks` 与 `KrPlatformReceipts` 分属两个库，
`DeviceTaskQueue.TrimAsync` 清理任务记录时不会触及 KR 回执库；回执任务按 `TaskId` 查不到任务时按失败项回执。
KR 回执库自身只清理已终态（`Sent` / `Failed`）且超过保留天数的旧记录，`Pending` 永不清理。
