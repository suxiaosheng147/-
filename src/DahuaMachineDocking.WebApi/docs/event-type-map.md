# 门禁事件字段映射与去重规则

> 适用：`GET /api/events*` 返回的字段、`AcsEvents` 表、转发给下游的 `Events` 报文。
> 本文只描述"平台怎么理解设备事件"，**不改变设备侧报文与参数**。

## 1. 三条写入通道

| 通道 | `Source` | 数据来源 | 是否有抓拍图 |
|---|---|---|---|
| 实时回调 | `Sdk` | `DahuaSdkService.OnAnalyzerData` → `NET_DEV_EVENT_ACCESS_CTL_INFO` | 有（回调 buffer 直接落盘） |
| 历史对账 | `Reconcile` | `QueryDoorRecord.Query`（SDK `FindRecord`/`FindNextRecord`） | 有（设备侧按文件名下载） |
| 手工补录 | `Manual` | `POST /api/events/manual` | 可选（传 `pictureFileName`） |

三条通道**共用同一去重键**，因此"回调已入库 + 对账又拉到"不会重复落地，也不会重复转发。

## 2. 去重键

```
DedupKey = {设备标识}:{人员}:{卡号}:{事件时间:yyyyMMddHHmmss}
DedupHash = SHA256(DedupKey)
```

- **不含门号**：对账通道（`QueryDoorRecord` 返回的 `Events`）拿不到门号，含进去会让回调与对账算出不同的键 → 重复入库。门号仍然作为普通字段存储。
- 卡号归一化为大写；空值用 `-` 占位。
- 事件时间取设备墙钟（回调按 UTC+8 修正），不做时区换算。
- `force=true`（手工补录）会追加 `:force:{随机后缀}`，允许写重复行。

## 3. 业务事件编号（与下游一致，不可改）

```
eventId = {设备标识}_{人员}_{yyyyMMddHHmmss}
```

对应 `AcsEvents.EventSerialNo`，下游平台一直按它幂等。

## 4. 事件类型映射（大华 → 平台）

| 大华设备字段 | 平台字段 | 说明 |
|---|---|---|
| `emOpenMethod`（`EM_ACCESS_DOOROPEN_METHOD`） | `VerifyMode` / `eventType` | 人脸类 → `face` + `196893`；刷卡 → `card` + `198914`；密码 / 指纹 / 二维码 / 远程 / 按钮 → 对应 `VerifyMode` + `198914` |
| `bStatus` | `ExtEventResult` | `true` 成功 / `false` 失败（失败事件也入库，但**不推送**下游） |
| `nErrorCode` | `ExtEventErrorCode` / `ExtEventErrorMessage` | 失败原因，码表见 `Services/EventPipeline/AccessControlErrorCodes.cs` |

说明：
- **认证方式以大华 `emOpenMethod` 为准**，不再用"有没有抓拍图"猜测；
  报文里同时输出 `ExtEventOpenMethod`（码值）+ `ExtEventOpenMethodName`（中文，如"人脸识别开门"/"密码开门"/"远程开门"）。
- 平台次类型 `Minor`（门禁事件）直接取大华 `emOpenMethod` 原值：
  `16` 人脸 / `2` 刷卡 / `1` 密码 / `7` 指纹 / `15` 二维码 / `18` 人脸+身份证 …
  （完整码表见 `AccessControlOpenMethods`），比粗粒度的 75/1 更细；失败由 `ExtEventResult` 表达；
  查询接口另给 `minorName` 中文名。
- 对账 / 手工补录通道没有 `emOpenMethod`，退回按 `eventType` 推断（`196893`→`16` 人脸，否则 `2` 刷卡）。
  转发白名单对老数据里的 `75`/`1` 旧码仍兼容（`75`→人脸 / `1`→刷卡）。
- `eventType` 码保持 `196893` / `198914`（表示认证方式，下游按它幂等）。
- 查询接口 `eventTypeName`：人脸成功=人脸认证通过、刷卡成功=合法卡比对通过、
  密码/指纹/二维码/远程等=大华开门方式名、失败=人脸认证失败 / 刷卡认证失败 / 认证失败
  （配合 `result` / `errorCode` / `errorMessage` / `openMethod` / `openMethodName` 一起看）。
- 若设备侧开放更多开门方式码，只需在 `AcsEventEnvelope.FromEvents` 的映射里补规则，不影响存储结构。

## 5. 图片

| 字段 | 说明 |
|---|---|
| `PictureFileNames` | 平台落盘的图片文件名（JSON 数组文本），通过 `GET /api/events/pictures/{文件名}` 取图 |
| `PictureUrl` | 设备侧图片外链（`ExtEventPictureURL`），可直接访问时使用 |

平台落盘规则（沿用改造前，未改动）：
`{Settings:PicturePath}\{设备SN}\{yyyyMMdd}\{eventId}.jpg`

查询接口返回：
- `pictures`：文件名数组
- `pictureUrls`：可访问 URL 数组（前缀取 `Dahua:EventStore:PictureUrlPrefix`，留空回退 `Settings:PictureUrl`，再空则用相对路径 `/api/events/pictures`）

## 6. 时间字段

| 列 | 含义 |
|---|---|
| `EventTime` | 设备事件时间（墙钟，已按 UTC+8 修正） |
| `ReceivedAt` | 平台接收时间 |
| `EnqueuedAt` | 入队时间 |
| `StoredAt` | 入库时间 |

库里统一存 UTC ticks（BIGINT），读出时按 `Dahua:Time:TimeZone`（默认 `China Standard Time`）还原偏移，因此 SQLite / MySQL / SQL Server 三库显示一致。

## 7. 转发（下游报文）

- `AcsEvents.ForwardPayload` 保存转发给下游的 `Events` JSON 原文，转发时原样投递，不重新组装 → 下游报文格式不受影响。
- 只转发"本次真正新增入库"的事件（按 `InsertedKeys` 判定）；重复事件计入 `forwardDuplicates`，不发下游。
- 转发目标由 `AlarmForward:Targets` 决定（MSMQ / HTTP 可混用）；留空则事件只入库、不外发。
