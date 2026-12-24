# DahuaMachineDocking.WebApi

大华（Dahua）门禁/考勤设备对接服务。基于大华原生 SDK（`dhnetsdk.dll`）长期监听设备主动注册，维持设备会话与实时事件订阅，并把门禁事件、人员/卡/人脸/门禁计划下发、平台数据同步统一收敛为一套 Web API + 后台任务服务。

> 本服务是**常驻进程**，不是普通的请求-响应 Web API：设备注册监听、实时事件、定时任务、任务队列消费者都在后台运行。部署方式（Windows 服务 / 计划任务 / IIS）与注意事项见 [部署说明](部署说明.md)。

## 功能概览

- **设备接入**：大华 SDK 主动注册监听（默认 `8023`，TCP+UDP）、设备登录会话管理、掉线探活与假在线清理、远程校时。
- **门禁下发**：人员 / 卡 / 人脸 / 门权限 / 周计划 / 假日计划的写入与查询；支持同步直发与**任务队列**两种模式。
- **平台同步**：以 `KrSetting` 适配器拉取平台增量（人员 / 门禁 / 请假 / 事件），经统一编排下发设备并回执平台。
- **事件管线**：实时回调 / 历史对账 / 手工补录三通道采集门禁事件，统一入库（按去重键幂等）并按规则转发下游（MSMQ / HTTP）。
- **运维能力**：接口鉴权（AccessToken）、任务追踪与重试、事件查询、健康检查（`/health*`）、Prometheus 指标（`/metrics`）、Swagger UI。

## 技术栈与项目结构

解决方案 `DahuaMachineDocking.WebApi.sln` 由四个项目组成，依赖方向单向：

```
WebApi（宿主）  ──▶  Dahua.Platform（业务）  ──▶  Dahua.Sdk（底座）  ──▶  NetSDKCS（原生封装）
      └──────────────────┬──────────────────────┬──────────────────────┘
                         └──────────── 均直接或间接引用 ────────────┘
```

| 项目 | 程序集 | 职责 |
|---|---|---|
| [`src/NetSDKCS`](../NetSDKCS) | `NetSDKCS` | 大华 SDK 的 P/Invoke 原生结构体与方法封装 |
| [`src/Dahua.Sdk`](../Dahua.Sdk) | `Dahua.Sdk` | SDK 底座：设备会话、设备门面、SDK 拼装、平台无关的设备 DTO 与出口契约；**不认识平台与宿主业务** |
| [`src/Dahua.Platform`](../Dahua.Platform) | `Dahua.Platform` | 平台业务：平台适配器（KrSetting）、同步编排、命令下发、回执与队列；依赖 SDK，不依赖宿主 |
| [`src/DahuaMachineDocking.WebApi`](.) | `DahuaMachineDocking.WebApi` | 宿主：Controllers / 中间件 / 模块注册 / 定时任务 / 事件管线 / 任务与事件库 / 配置 |

目标框架均为 **.NET 8**；仅 x64 Windows 部署（`WINDOWS_X64`，原生 dll 为 64 位）。分层设计详见 [架构设计](docs/architecture.md)。

## 目录导览（宿主项目）

```
src/DahuaMachineDocking.WebApi/
├── Controllers/           HTTP 接口（见 docs/api-reference.md）
├── Endpoints/             最小 API：健康检查 / 指标
├── Middleware/            鉴权 / 异常处理
├── Modules/               依赖注入模块注册
├── Customize/             通用设备定时任务（校时 / 看门狗）
├── Services/
│   ├── Auth/              客户端与 token 管理
│   ├── EventPipeline/     事件入库、队列、转发、抓拍投递
│   ├── Tasks/ / Queue/     任务存储与队列
│   └── ...                设备任务执行、定时清理等
├── Data/                  EF Core 上下文（任务库 / 事件库 / 鉴权库）
├── Dtos/  Models/  Options/  出入参 DTO 与配置绑定
├── wwwroot/               内置静态页（events.html）
├── appsettings.json       主配置
├── nlog.config            日志配置
└── docs/                  本文档库
```

## 快速开始

```bash
# 构建（0 警告 0 错误）
dotnet build DahuaMachineDocking.WebApi.sln -c Release

# 发布
dotnet publish src/DahuaMachineDocking.WebApi/DahuaMachineDocking.WebApi.csproj -c Release -o C:\Services\DahuaDocking

# 运行（开发）
dotnet run --project src/DahuaMachineDocking.WebApi/DahuaMachineDocking.WebApi.csproj
```

发布目录须包含：`DahuaMachineDocking.WebApi.exe`、`appsettings.json`、`nlog.config`、`dhnetsdk.dll`、`dhconfigsdk.dll`（原生 dll 必须与程序集同目录）。生产部署优先按 [部署说明](部署说明.md) 配置为 Windows 服务。

## 配置要点

所有配置集中在 `appsettings.json`，主要配置节：

| 配置节 | 用途 |
|---|---|
| `Platform:KrSetting` | 平台接口地址、校验码、记录数（平台接口配置的唯一来源） |
| `Dahua:Device` | 设备登录凭据、注册监听地址/端口、抓拍图目录与外链 |
| `Dahua:TaskQueue` | 任务库（Sqlite / MySql / SqlServer）与重试/保留策略 |
| `Dahua:EventStore` / `EventQueue` / `EventReconcile` | 事件库、事件队列、历史对账 |
| `Dahua:TimeSync` / `Dahua:Time` | 设备校时与事件时区 |
| `Dahua:ApiAuth` | 接口鉴权（**生产须 `Enabled=true`**） |
| `Dahua:AlarmForward` | 事件下游转发目标（MSMQ / HTTP） |
| `Platform:KrSetting:QueueMode` | KrSetting 平台同步走任务队列的开关与回执参数 |
| `Crontab` | 各定时任务 Cron 表达式 |
| `DeviceRegister` / `DeviceWatchdog` | 注册监听重试与掉线判定 |

> 上线前务必把 `Dahua:Device:ServerAddress` 改为网卡 IP 或 `0.0.0.0`（不能是 `127.0.0.1`），并确认设备端注册端口与 `InitPort` 一致、防火墙已放行 TCP+UDP。详见 [部署说明 · 上线检查清单](部署说明.md)。

## API 与文档

启动后 Swagger UI：`http://<服务器IP>:5118/swagger`，健康检查：`/health`、`/health/live`、`/health/ready`。

**文档索引**（均在 `src/DahuaMachineDocking.WebApi/docs/`）：

- [架构设计](docs/architecture.md) — 三层拆分、依赖方向、关键设计决策
- [API 接口参考](docs/api-reference.md) — 全量端点、DTO、鉴权与错误语义
- [重构与迁移说明](docs/refactor-notes.md) — 本次改造内容与行为等价口径
- [API 迁移说明（旧路由对照）](docs/api-migration.md)
- [队列模式](docs/queue-mode.md) — 人员/门禁/请假走任务队列
- [抓拍事件投递链路](docs/event-ingest.md)
- [报警转发](docs/alarm-forward.md)
- [门禁事件字段映射与去重](docs/event-type-map.md)
- [部署说明](部署说明.md) — Windows 服务 / 计划任务 / IIS 三种部署方式
