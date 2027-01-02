---
status: implemented
feature: messaging-channels
phase: slack-channel
---

# 可插拔消息通道基础架构与 Slack 插件实施记录

## 1. 架构与扩展性落地

完全对标外部智能体适配层（`src/core/integrated-agent/`），建立独立的可插拔消息通道体系：

1. **纯抽象层（`src/core/PeonyAI.Abstractions/Core/Channels/`）**
   - `ChannelMetadata.cs`：`ChannelProviderDescriptor`、`ChannelCapabilities`、`ChannelFieldDescriptor`、`ScheduleNotifyCondition`。
   - `ChannelModels.cs`：`ChannelConfig`、`ChannelBinding`、`ChannelConnectionStatus`、`OutboundNotificationMessage`、`ChannelSendResult`、`InboundChannelMessage`、`InboundApprovalAction`。
   - `IChannelProvider.cs`：`IChannelProvider`、`IOutboundChannelSender`、`IBidirectionalChannelHost`、`IChannelRepository`、`IChannelBindingRepository`、`IChannelSecretStore`。
   - 后续新增 Discord / Telegram / 飞书 / 钉钉 / 企业微信时，仅需在 `src/core/integrated-channel/` 下新建独立项目并注册 DI，核心代码与桌面端表单均自动发现，无需修改。
2. **持久化与三数据库迁移**
   - 新增 `channels`（非敏感配置）与 `channel_bindings`（外部聊天线程 ↔ Peony 任务会话绑定）实体与仓储。
   - 扩展 `schedules` 表支持 `notification_channel_ids_json` 与 `notify_on`。
   - 同步生成 SQLite、PostgreSQL、SQL Server 的 `AddMessagingChannels` EF Core 迁移（总迁移数 3，总表数 16）。
3. **核心编排层（`src/core/PeonyAI/Channels/`）**
   - `ChannelRegistry`：自动聚合所有 `IChannelProvider`。
   - `InMemoryChannelSecretStore`：凭据仅驻留进程内存，绝不落盘到数据库。
   - `OutboundNotificationDispatcher`：接入 `ScheduleExecutor`，按 `Never / OnFailure / OnSuccess / Always` 自动推送定时任务执行摘要。
   - `ChannelSessionRouter`：统一实现白名单安全拦截（空名单默认拒收入站指令）、远程斜杠指令（`/new`、`/agent`、`/stop`、`/status`、`/help`）、线程会话复用、默认 `AskBeforeEdit` 权限模式，以及审批事件转发与远程按钮回调唤醒 `IApprovalBroker`。
   - `ChannelConnectionHostedService`：托管所有双向长连接生命周期与配置/密钥变更热重载。
   - `ChannelService`：供 API 控制器调用的通道目录、CRUD、密钥同步与测试推送应用服务。
4. **独立 Slack 插件（`src/core/integrated-channel/PeonyAI.Channels.Slack/`）**
   - 严格单向引用 `PeonyAI.Abstractions` 与 `Microsoft.Extensions.Http`。
   - `SlackOutboundSender`：支持 Bot Token `chat.postMessage`（含线程回复与 Block Kit 交互式审批按钮）及 Incoming Webhook 降级。
   - `SlackSocketModeHost`：通过 `apps.connections.open` 建立零公网 IP 主动出站 WebSocket 长连接，立即 ACK `envelope_id`，解析频道 `@Bot` 提及、私聊 DM 与 `block_actions` 审批按钮，自动忽略机器人消息防环并支持指数退避断线重连。
5. **Web API 与桌面端**
   - `ChannelsController` 提供 `/api/channels/catalog`、`GET/POST /api/channels`、`PUT /api/channels/{id}/secrets`、`POST /api/channels/{id}/test`、`DELETE /api/channels/{id}`，并补齐 `channel.invalid_configuration` 中英文错误资源。
   - 桌面端将「技能和工具 → 外部连接」升级为元数据驱动的「消息通道 / Channels」页面（`ChannelsPanel`），凭据经 Electron `safeStorage`（`channel:{channelId}:{fieldKey}`）加密保存并在宿主连通时自动同步。
   - 定时任务编辑表单支持配置推送条件与目标消息通道。

## 2. 验证结果

- `dotnet build PeonyAI.slnx -c Release`：通过（0 错误、0 警告）。
- `dotnet test tests/PeonyAI.Tests/PeonyAI.Tests.csproj -c Release --no-build`：全量通过（212/212，含新增 `MessagingChannelTests` 5 项测试及 3 数据库迁移校验）。
- `npm --prefix src/app/desktop run build`：通过（TypeScript 编译 + Electron/Vite 打包无报错）。
- `npm --prefix src/app/desktop test -- --run`：通过（9 个测试文件、55/55 用例全绿）。
- `eslint`（变更的 6 个桌面端源码文件）：0 错误、0 警告。
