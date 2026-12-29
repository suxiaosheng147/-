# API 迁移说明（/api/v1 → /api/*）

> 适用版本：引入事件库 / 队列 / 鉴权 / 任务增强之后的版本。
> **这是一次破坏性变更**：路由、响应结构、枚举命名、HTTP 语义同时改变。
> **不变的部分**：请求体字段、设备侧参数与下发逻辑（`NetSDKCS`、`Distribute/*`、`Customize/*`）。

## 1. 上线顺序（必须按此执行）

1. 部署本版本（`Dahua:ApiAuth:Enabled` 默认 `true`）。
2. 从启动日志取默认客户端密钥（只打印一次）：
   ```
   接口鉴权：已生成默认客户端密钥（只打印这一次，请立即保存）
     client_id     = dahua-acs
     client_secret = <43 位>
   ```
3. 对接方调用 `POST /api/auth/token` 换取 `accessToken`。
4. 对接方把请求前缀从 `/api/v1/...` 改为下文对照表的新路径，并带上 token。

> 未带 token 的 `/api/*` 请求一律 `401`；`/health`、`/swagger`、`/events.html`、`/` 不受鉴权保护。

## 2. 统一响应结构

旧：
```json
{ "status": true, "errType": 0, "message": "操作成功", "rights": null, "data": { } }
```
新：
```json
{ "success": true, "code": 0, "message": "操作成功", "data": { } }
```

- 成功：HTTP 200，`success=true`，`code=0`。
- 参数/前置条件错误：HTTP 400，`success=false`，`code=400`。
- 资源不存在：HTTP 404，`code=404`。
- 设备侧失败（SDK/设备拒绝）：HTTP 502，`code` 为对应错误码。
- 事件库未就绪：HTTP 503，`code=503`。

## 3. 路由对照

| 能力 | 旧路径 | 新路径 |
|---|---|---|
| 人员下发 | `POST /api/v1/person/issue` | `POST /api/access-control/persons/issue` |
| 人员删除 | `POST /api/v1/person/delete` | `POST /api/access-control/persons/delete` |
| 人员查询 | `POST /api/v1/person/get` | `POST /api/access-control/persons/get` |
| 人员门权限 | `POST /api/v1/person/permission` | `POST /api/access-control/persons/permission` |
| 卡下发 | `POST /api/v1/card/issue` | `POST /api/access-control/cards/issue` |
| 卡删除 | `POST /api/v1/card/delete` | `POST /api/access-control/cards/delete` |
| 卡查询 | `POST /api/v1/card/get` | `POST /api/access-control/cards/get` |
| 卡列表 | `POST /api/v1/card/list` | `POST /api/access-control/cards/list` |
| 人脸下发 | `POST /api/v1/face/issue` | `POST /api/access-control/faces/issue` |
| 人脸删除 | `POST /api/v1/face/delete` | `POST /api/access-control/faces/delete` |
| 人脸查询 | `POST /api/v1/face/get` | `POST /api/access-control/faces/get` |
| 人脸照片下载 | `POST /api/v1/face/download` | `POST /api/access-control/faces/download` |
| 门禁配置写入 | `POST /api/v1/door/settime` | `PUT /api/access-control/doors/config` |
| 门禁配置读取 | `GET /api/v1/door/config` | `GET /api/access-control/doors/config` |
| 周计划读取 | `GET /api/v1/schedule/week` | `GET /api/access-control/plan-templates/week` |
| 周计划设置 | `POST /api/v1/schedule/week` | `POST /api/access-control/plan-templates/week` |
| 假日配置读取 | `GET /api/v1/schedule/holiday` | `GET /api/access-control/plan-templates/holiday` |
| 假日配置设置 | `POST /api/v1/schedule/holiday` | `POST /api/access-control/plan-templates/holiday` |
| 设备门禁记录查询 | `POST /api/v1/attendance/query` | `POST /api/access-control/events/search` |
| 在线设备列表 | `GET /api/v1/device/list` | `GET /api/devices` |
| 设备详情 | `GET /api/v1/device/{deviceSn}` | `GET /api/devices/{deviceSn}` |
| 设备初始化 | `POST /api/v1/device/init` | `POST /api/devices/{deviceSn}/init` |
| 手动同步 | `POST /api/v1/device/sync` | `POST /api/devices/{deviceSn}/sync` |
| 设备下线 | `POST /api/v1/device/logout` | `DELETE /api/devices/{deviceSn}/session` |
| 任务详情 | `GET /api/v1/task/{taskId}` | `GET /api/tasks/{taskId}` |
| 任务列表 | `GET /api/v1/task` | `GET /api/tasks` |
| 任务统计 | `GET /api/v1/task/stats` | `GET /api/tasks/stats` |

新增能力（旧版本没有）：

| 能力 | 路径 |
|---|---|
| 任务分页 / 重试 / 取消 | `GET /api/tasks/page`、`POST /api/tasks/{id}/retry`、`DELETE /api/tasks/{id}` |
| 事件库查询 / 详情 / 维度 | `GET /api/events`、`GET /api/events/{id}`、`GET /api/events/facets` |
| 事件管道状态 | `GET /api/events/status` |
| 手工补录 | `POST /api/events/manual`（默认走队列，`directToStore=true` 直入库） |
| 历史对账补漏 | `POST /api/events/reconcile` |
| 抓拍图 | `GET /api/events/pictures/{fileName}` |
| 接口鉴权 | `POST /api/auth/token`、`GET /api/auth/token/verify`、`/api/auth/clients*`、`/api/auth/access-logs`、`/api/auth/access-ips` |
| 设备 / SDK 状态 | `GET /api/devices/sdk`、`POST /api/devices/listen`、`GET /api/system/sdk` |
| 健康检查 | `GET /health`（免鉴权） |

## 4. 请求体保持不变

以下字段名、类型、取值范围、含义与旧版本完全一致，**不需要修改请求体**：

- 公共：`deviceSn`、`userId`（设备侧用户 ID，替代原 `personType` + `personId`，由调用方自行拼装）
- 人员：`personName`、`sex`、`door`、`code`、`classId`
- 卡：`cardId`
- 人脸：`photoUrl`
- 门禁：`groupId`、`method`、`name`、`fromTime1..4`、`toTime1..4`、`timePeriods`、`holidayGroupDatas`
- 计划：周计划 / 假日组的原有字段
- 考勤：`startTime`、`endTime`、`report`

示例（仅路径与响应变化）：

```http
POST /api/access-control/persons/issue
Authorization: Bearer <accessToken>
Content-Type: application/json

{ "deviceSn": "188", "userId": "1010001-188", "personName": "张三", "door": 1 }
```

```json
{ "success": true, "code": 0, "message": "人员下发任务已受理",
  "data": { "taskId": "8f1c...", "deviceSn": "188", "taskType": "personIssue",
            "status": "pending", "detailUrl": "/api/tasks/8f1c..." } }
```

## 5. 枚举命名

| 旧 | 新 |
|---|---|
| `"PersonIssue"` | `"personIssue"` |
| `"Pending"` / `"Succeeded"` / `"Failed"` | `"pending"` / `"succeeded"` / `"failed"` |
| — | 新增 `"canceled"` |

## 6. 任务行为变化

- `taskId`：不再带 `T` 前缀，改为标准 UUID（如 `8f1c0c1e-...`）。历史任务仍可按原 ID 查询。
- 设备离线：任务不再立即失败，按 `maxAttempts`（默认 3）退避重试（`nextAttemptAt` 给出下次时间），超限才置 `failed`。
- 新增 `DELETE /api/tasks/{id}` 取消 `pending` 任务。

## 7. 事件相关行为变化

- 实时刷脸/刷卡事件现在**先入库再转发**：同一事件重复上报只入库一行、只转发一次。
- 转发报文（`Events` JSON）与旧版本逐字段一致（来源为设备原始报文）。
- 转发失败不再导致事件丢失：事件已在库中，可查 `GET /api/events` 并用事件编号与下游对账。

## 8. 上线自检清单

- [ ] `GET /health` 返回 `status=healthy`（SDK 已初始化）
- [ ] `POST /api/auth/token` 能换到 token
- [ ] 不带 token 调 `/api/anything` 返回 `401`
- [ ] `/api/v1/*` 返回 `404`（旧路由已下线）
- [ ] 人员 → 卡 → 人脸 → 门权限 → 周计划 → 假日计划 各跑一次（真机验证）
- [ ] `GET /api/tasks/{taskId}` 能看到 `succeeded`
- [ ] `GET /api/events` 能看到刷脸/刷卡事件（含抓拍图 URL）
