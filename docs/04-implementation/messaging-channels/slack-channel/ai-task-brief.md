---
id: task-brief-slack-channel
title: 消息通道底座与 Slack 插件 · AI 任务简报
document_type: task-brief
status: draft
authors:
  - name: GitHub Copilot
    role: agent
reviewers: []
created: 2026-12-31
updated: 2026-12-31
---

<!-- markdownlint-disable MD025 -->

# 消息通道底座与 Slack 插件 · AI 任务简报

> 经用户确认 [实施范围](../scope.md) 后按本简报逐步实施。

## 1. 目标与依据

- **目标**：构建插件化消息通道底座（`PeonyAI.Abstractions` + `PeonyAI` + EF Core 持久化）与独立插件 `PeonyAI.Slack`（单向 Webhook/Web API 推送 + Socket Mode 双向对话与审批），并打通定时任务推送与桌面端「消息通道」管理界面。
- **依据**：[实施范围](../scope.md)、[架构设计](../../../02-architecture/architecture.md)、[详细设计](../../../03-detailed-design/detailed-design.md)。
- **现有能力**：见 [实施范围 §2](../scope.md#2-当前基线与复用)。

## 2. 修改范围

- **允许修改或新建**：
  - `src/core/PeonyAI.Abstractions/Core/Channels/**`（新建纯契约）
  - `src/core/PeonyAI.Abstractions/Core/Scheduling/ScheduleDefinition.cs`（扩展可选通知通道与触发条件字段）
  - `src/core/PeonyAI/Channels/**`（新建注册表、出站分发器、入站会话路由器、长连接托管服务、业务服务）
  - `src/core/PeonyAI/Scheduling/ScheduleExecutor.cs`、`src/core/PeonyAI/PeonyAIBuilderExtensions.cs`
  - `src/core/integrated-channel/PeonyAI.Slack/**`（新建独立 Slack 插件项目，仅引用 `PeonyAI.Abstractions`）
  - `PeonyAI.slnx`（加入 `PeonyAI.Slack`）
  - `src/providers/persistence/**`（新增 `ChannelEntity`、`ChannelBindingEntity`、仓储及 SQLite / PostgreSQL / SQL Server 三库迁移 `AddMessagingChannels`）
  - `src/webapi/PeonyAI.Api/Controllers/ChannelsController.cs`、`src/webapi/PeonyAI.Api/Extensions/PeonyAIServiceCollectionExtensions.cs`、`src/webapi/PeonyAI.Api/PeonyAI.Api.csproj`
  - `src/app/desktop/src/**`（`host-client.ts`、`app.tsx` 密钥同步、`channels-panel.tsx`、`skills-view.tsx`、`schedules-view.tsx`、i18n 与样式）
  - `tests/PeonyAI.Tests/MessagingChannelTests.cs`、`tests/PeonyAI.Tests/EntityFrameworkRepositoryTests.cs`
- **不做与禁止修改**：
  - `PeonyAI.Slack` 禁止反向引用 `PeonyAI`、`PeonyAI.Api` 或任何外部 Agent 适配器。
  - 不修改现有 `safeStorage` 的 `model:` 密钥前缀与模型认证逻辑。
  - 不在数据库中明文保存任何 Slack Webhook URL、Bot Token 或 App-Level Token。
- **编码前必读**：
  - [AGENTS.md](../../../../AGENTS.md)
  - [.github/copilot-instructions.md](../../../../.github/copilot-instructions.md)
  - [karpathy-guidelines](../../../../.github/skills/karpathy-guidelines/SKILL.md)
  - [C# 规范](../../../../.github/instructions/csharp.instructions.md)
  - [.NET 测试规范](../../../../.github/instructions/dotnet-testing.instructions.md)
  - [桌面端规范](../../../../.github/instructions/desktop.instructions.md)

## 3. 实施步骤与验证

| 步骤 | 实现要求与位置 | 对应验证 |
| ---- | -------------- | -------- |
| 1. 抽象契约 | 在 `PeonyAI.Abstractions/Core/Channels/` 定义 `ChannelProviderDescriptor`、`ChannelFieldDescriptor`、`ChannelCapabilities`、`ChannelConfig`、`ChannelBinding`、`OutboundNotificationMessage`、`InboundChannelMessage`、`InboundApprovalAction`、`IChannelProvider`、`IOutboundChannelSender`、`IBidirectionalChannelHost`、`IChannelRepository`、`IChannelBindingRepository`、`IChannelSecretStore` | `dotnet build src/core/PeonyAI.Abstractions/PeonyAI.Abstractions.csproj -c Release` |
| 2. 持久化与三库迁移 | 在 EF Core 共享层新增 `ChannelEntity`、`ChannelBindingEntity`、`ChannelRepository`、`ChannelBindingRepository`，扩展 `ScheduleEntity` 通知配置字段，并为 SQLite / PostgreSQL / SQL Server 生成 `AddMessagingChannels` 迁移 | 更新并运行 `EntityFrameworkRepositoryTests` 验证三库模型与迁移一致 |
| 3. 核心通道编排 | 在 `PeonyAI/Channels/` 实现 `ChannelRegistry`、`InMemoryChannelSecretStore`、`OutboundNotificationDispatcher`、`ChannelSessionRouter`（白名单 + `/new` `/agent` `/stop` `/status` `/help` + 审批桥接）、`ChannelConnectionHostedService` 与 `ChannelService`；在 `ScheduleExecutor` 接入出站推送 | 编写 `MessagingChannelTests` 覆盖白名单拦截、会话绑定、指令切换、审批回传与定时推送 |
| 4. 独立 Slack 插件 | 新建 `src/core/integrated-channel/PeonyAI.Slack`（仅引用 `PeonyAI.Abstractions` 与 `Microsoft.Extensions.Http`），实现 `SlackChannelProvider`、`SlackOutboundSender`（Incoming Webhook + `chat.postMessage`）、`SlackSocketModeHost`（`apps.connections.open` + `ClientWebSocket` 心跳/断线重连 + Block Kit 审批交互）、`SlackServiceCollectionExtensions.AddPeonyAISlack()` | 单元测试覆盖 Slack 事件解析、Webhook 载荷构造、Block Kit 审批动作解析与 Socket Mode 帧应答（`envelope_id` ACK） |
| 5. API 装配 | 新增 `ChannelsController`（`/api/channels/catalog`、`/api/channels` CRUD、`/api/channels/{id}/secrets`、`/api/channels/{id}/test`、`/api/channels/{id}/status`），在 `PeonyAI.Api` 注册 `AddPeonyAISlack()` | `dotnet build PeonyAI.slnx -c Release` + 全量 `PeonyAI.Tests` 通过 |
| 6. 桌面端 UI 与密钥同步 | 在 `app.tsx` 同步 `channel:` 前缀加密凭据；升级「技能和工具 → 消息通道」为元数据驱动动态表单（支持启停、白名单、发送测试消息与实时连接状态）；在「定时任务」表单补充通知通道勾选与触发条件 | `npm --prefix src/app/desktop run build`、ESLint、Vitest 与真实 Electron E2E 验证 |

## 4. 验收与交付

- **完成条件**：见 [实施范围 §6](../scope.md#6-完成条件)。
- **测试依据**：`tests/PeonyAI.Tests/MessagingChannelTests.cs`、`tests/PeonyAI.Tests/EntityFrameworkRepositoryTests.cs`、桌面端 Vitest 与 Electron E2E。
- **环境要求**：.NET 11 SDK、Node 22、Electron；真实 Slack 联调需要用户提供自己的 Slack App `xapp-` / `xoxb-` 或 Incoming Webhook URL（自动化测试使用本地可控桩服务验证完整协议交互）。

```shell
dotnet build PeonyAI.slnx -c Release
dotnet test tests/PeonyAI.Tests/PeonyAI.Tests.csproj -c Release --no-build
npm --prefix src/app/desktop run build
npm --prefix src/app/desktop test -- --run
```

## 5. 风险与待确认项

- 见 [实施范围 §5](../scope.md#5-待确认项)。
- Slack Socket Mode 长连接在电脑休眠唤醒后可能出现半开 TCP，需在 `SlackSocketModeHost` 内置心跳超时检测与指数退避重连，避免假在线。
