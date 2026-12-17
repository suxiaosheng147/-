# 报警转发（AlarmForward）

事件成功入库之后，由**消费端**（`AcsEventQueueConsumerService`）调用 `AcsAlarmForwardService` 决定
「这条事件要不要外发、发到哪」。SDK 回调只负责入队，不做判定。

## 一、配置

```jsonc
"AlarmForward": {
  "Enabled": true,                       // 总开关：false = 只入库不外发
  "OpenMethods": [],                     // 允许转发的开门方式（大华 emOpenMethod 码值），留空 = 全部
  "RequirePictureForFace": true,         // 人脸类必须带有效抓拍图才转发
  "Targets": [
    { "Name": "event-queue", "Type": "Msmq", "Address": ".\\Private$\\haikangevent" },
    { "Name": "platform", "Address": "http://192.168.1.124:7845/AcsEvent",
      "Method": "POST", "TimeoutSeconds": 5, "ContentType": "application/json",
      "Headers": { "Authorization": "Bearer <token>" } }
  ]
}
```

| 键 | 说明 |
|---|---|
| `Enabled` | 缺省 = 开启；`false` 时事件只入库 |
| `OpenMethods` | 大华 `emOpenMethod` 码值列表：`16` 人脸、`2` 刷卡、`1` 密码、`7` 指纹、`15` 二维码、`5` 远程、`6` 按钮；含人脸的组合（18/19/23/25/26/27）按人脸处理。**留空 = 全部方式都转发** |
| `RequirePictureForFace` | `true`（默认）= 人脸类必须带图片，无图只入库不外发 |
| `Targets` | 投递目标列表；**留空 = 事件只入库、不外发** |
| `Targets[].Type` | `Msmq` / `Http`；**留空时按地址判断**：`http://`、`https://` 开头 → Http，其它按 MSMQ 路径 |
| `Targets[].Address` | MSMQ 队列路径（不存在会自动创建）或 HTTP 地址 |
| `Targets[].Method` / `TimeoutSeconds` / `ContentType` / `Headers` | 仅 HTTP 目标；非 2xx 视为失败 |

## 二、判定规则

1. **认证失败不推送**（固定，无需配置）：事件信封的 `Result`（设备 `bStatus`）为 `false` 时直接跳过，
   失败事件照常入库供查询；`Result = null`（对账 / 手工补录通道）不受限制。
2. **开门方式白名单**：信封 `OpenMethod`（大华 `emOpenMethod`）命中 `OpenMethods` 才转发；
   `OpenMethods` 留空 = 不限制。对账 / 手工补录没有该字段 → 按次类型 `Minor`（大华 `emOpenMethod` 原值）推断认证方式。
3. **人脸类要求图片**：`RequirePictureForFace=true` 时，人脸方式且 `PictureFileName` 为空 → 跳过。
4. 不命中 → 跳过（事件照常入库）。

> **成败与认证方式是两件事**：门禁事件的 `Minor` 直接存大华 `emOpenMethod` 原值
> （`16` 人脸 / `2` 刷卡 / `1` 密码 / `7` 指纹 / `15` 二维码 …，码表见 `AccessControlOpenMethods`），
> 成败由设备的 `bStatus`（`ExtEventResult`）判定，两者是独立维度。转发白名单对老数据里的 `75`/`1` 旧码仍兼容。

## 三、投递与失败语义

- 同一条报文（`Events` JSON）依次投递到所有目标；
- **单个目标失败不影响其它目标**，失败明细记 `LogWarning`；
- 事件此时已入库，**不重投整条消息**（多目标重投会让已成功的目标重复收），下游可按 `eventId` 幂等补发；
- 统计：`GET /api/events/status` 的 `forwarded` / `forwardSkipped` / `forwardFailed`。

> 与参考实现的差异：参考项目「任一目标失败 → 消费者重投整条消息」；本服务改为「尽力投递 + 记失败」，
> 因为本项目事件入库与转发是分离的，重投会连带重放入库流程。

## 四、排障

1. 启动日志应出现：
   ```
   报警转发已启用：N 个目标（name(address)…），开门方式 全部，人脸要求有图 True
   ```
   若显示「未配置 AlarmForward:Targets：事件只入库、不外发」，说明只入库不转发。
2. 事件是否外发：`GET /api/events/status` 看 `forwarded` / `forwardSkipped` / `forwardFailed`。
3. MSMQ 目标：`Get-MsmqQueue | Where-Object QueueName -eq 'private$\haikangevent'` 看 `MessageCount`
   （注意队列若有消费者会立刻被取走，计数可能一直是 0 —— 用一个临时队列验证更直观）。
4. HTTP 目标：日志里 `报警转发失败 N/M 个目标（…）：目标名(地址)：HTTP 500 …`。
