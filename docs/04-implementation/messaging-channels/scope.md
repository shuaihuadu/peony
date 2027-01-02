---
id: scope-messaging-channels
title: 消息通道扩展架构与 Slack 首个插件 · 实施范围
document_type: scope
status: draft
authors:
  - name: GitHub Copilot
    role: agent
reviewers: []
created: 2026-12-31
updated: 2026-12-31
---

<!-- markdownlint-disable MD025 -->

# 消息通道扩展架构与 Slack 首个插件 · 实施范围

> 建立与外部 Agent 适配器同构的插件化消息通道体系（支持单向推送与零公网 IP 双向操控智能体），并以 **Slack** 作为首个完整插件落地，验证扩展点完备性。

## 1. 目标与依据

- **目标**：
  1. 在 `PeonyAI.Abstractions` 与 `PeonyAI` 中建立高扩展性的消息通道抽象（元数据驱动配置表单 + 插件自注册 + 统一路由与审批桥接），使后续接入飞书、钉钉、企业微信、Telegram、Discord 等平台无需修改核心编排、定时调度或前端表单框架。
  2. 在独立插件项目 `src/core/integrated-channel/PeonyAI.Channels.Slack` 中实现 Slack 通道，支持 **Webhook 单向推送**（定时任务结果通知）与 **Socket Mode 双向长连接**（在 Slack 中直接操控任意内置/外部智能体并完成内联审批，无需公网 IP）。
  3. 升级桌面端「技能和工具 → 外部连接」为「消息通道」，并在「定时任务」中支持绑定通知通道与推送条件。
- **依据**：[需求说明](../../01-requirements/requirements.md)、[架构设计](../../02-architecture/architecture.md)、[详细设计](../../03-detailed-design/detailed-design.md)。

## 2. 当前基线与复用

| 路径 / 符号 | 当前能力 | 复用或调整方式 |
| ----------- | -------- | -------------- |
| `src/core/PeonyAI/Tasks/TaskExecutionCoordinator.cs` | 统一任务启动、事件持久化、SSE 广播与取消 | 直接复用，通过 `TaskService` / `Coordinator` 发起与取消远程通道触发的任务 |
| `src/core/PeonyAI/Approvals/InMemoryApprovalBroker.cs` | 异步挂起工具/外部 Agent 审批并接受 `SubmitDecision` | 直接复用，通道审批按钮/指令回调直接提交决策，与桌面端内联审批互斥竞争、先到先生效 |
| `src/core/PeonyAI/Scheduling/ScheduleExecutor.cs` | 执行定时计划并落盘 `schedule_runs` | 轻量扩展：注入 `OutboundNotificationDispatcher`，在执行完成/失败后按计划配置异步分发通知 |
| `src/core/PeonyAI/Models/InMemoryModelSecretStore.cs` + Electron `safeStorage` | 模型密钥仅存系统安全存储，宿主仅保留进程内副本 | 复用同一 `safeStorage` IPC（新增 `channel:{channelId}:{field}` 键前缀），在 `App.tsx` 连通后自动同步到宿主 `IChannelSecretStore` |
| `src/app/desktop/src/views/skills-view.tsx` (`connectors` 占位页) | 「技能和工具」二级菜单已预留 `connectors` 入口 | 复用该入口并升级为「消息通道 / Channels」管理页，基于后端目录动态渲染表单 |
| `src/providers/persistence/PeonyAI.Persistence.EntityFrameworkCore*` | 支持 SQLite / PostgreSQL / SQL Server 三库 EF Core 迁移 | 新增 `channels` 与 `channel_bindings` 两张表，并同步生成三库增量迁移 |

- **确需新增**：
  - `PeonyAI.Abstractions/Core/Channels/*`：通道目录元数据、能力标记、单向推送/双向长连接插件接口、仓储与凭据存储契约。
  - `PeonyAI/Channels/*`：`ChannelRegistry`、`OutboundNotificationDispatcher`、`ChannelSessionRouter`、`ChannelConnectionHostedService`、`ChannelService`。
  - `src/core/integrated-channel/PeonyAI.Channels.Slack`：零重型 SDK 依赖的纯 .NET Slack 插件（`ClientWebSocket` Socket Mode + Web API + Incoming Webhook + Block Kit 审批卡片）。
  - `PeonyAI.Api/Controllers/ChannelsController.cs`：通道目录、CRUD、密钥同步、连通性/推送测试与连接状态接口。

## 3. 范围

- **包含**：
  - 插件化通道架构（`IChannelProvider`、`IOutboundChannelSender`、`IBidirectionalChannelHost`、`ChannelProviderDescriptor`）。
  - 持久化：`channels`、`channel_bindings` 实体及 SQLite / PostgreSQL / SQL Server 三库迁移；定时任务模型扩展可选 `NotificationChannelIds` 与 `NotifyOn`（`Never` / `OnFailure` / `OnSuccess` / `Always`）。
  - **Slack 插件（`PeonyAI.Channels.Slack`）**：
    - 模式 1（单向通知）：Incoming Webhook URL 或 Bot Token + 默认频道 ID，支持定时任务结果推送与「发送测试消息」。
    - 模式 2（双向 Socket Mode）：`App-Level Token (xapp-...)` + `Bot Token (xoxb-...)`，支持私聊与频道 `@Bot` 对话、线程级多轮续聊、指令（`/new`、`/agent <id>`、`/stop`、`/status`、`/help`）、发送者白名单（`AllowedUserIds`）以及 Block Kit 审批按钮（允许一次 / 本次会话允许 / 拒绝）。
  - 桌面端：「消息通道」动态表单管理页 + 定时任务通知配置 + `safeStorage` 通道密钥自动同步。
- **不包含**：
  - 飞书 / 钉钉 / 企业微信 / Telegram 具体插件实现（将在本架构验证稳定后按独立子插件逐一接入）。
  - 公网中继服务器或隧道托管（Slack Socket Mode 纯本机出站 WebSocket，无需公网 IP）。
  - IM 端多模态文件/图片双向传输（留作后续迭代）。

## 4. 任务拆分

| 子任务 | 单一交付目标 | 前置依赖 | 主要验证 |
| ------ | ------------ | -------- | -------- |
| `slack-channel` | 落地通道插件底座 + `PeonyAI.Channels.Slack` 完整插件 + 持久化迁移 + 定时任务通知 + 桌面端管理 UI | 无 | 后端全量 MSTest（含三库迁移与模拟 Slack WebSocket/HTTP 行为测试）+ 桌面端 lint/build/Vitest/Electron E2E |

## 5. 待确认项

1. **安全默认策略**：通过 Slack 双向操控发起的任务，默认权限模式锁定为 **`AskBeforeEdit`（修改前询问）**（允许用户在桌面端为该通道手动调整为 `PlanOnly` 或 `AutoHandle`），且必须配置允许的 Slack `User ID` 白名单（留空时仅允许单向推送，拒绝入站操控，或提供“一键从最近被拒消息添加白名单”的配对辅助）。
2. **UI 入口位置**：复用「技能和工具 → 外部连接」升级为「消息通道 / Channels」，还是放到「设置」一级菜单？
3. **Slack 首次交付范围**：是否一次同时交付 **Slack Webhook 推送 + Slack Socket Mode 双向操控 + 审批按钮**（推荐，一次把整套插件契约验证透），还是先只做 Webhook 推送？

## 6. 完成条件

- 新增第三方消息平台（如飞书、钉钉）仅需在 `src/core/integrated-channel/` 新建项目并调用 `services.AddPeonyAI<Platform>()`，无需修改 `PeonyAI` 核心路由、调度器或前端表单代码。
- 定时任务执行完成/失败时按配置向绑定的 Slack 通道推送格式化摘要；失败不影响定时任务结果落盘。
- Slack Socket Mode 启用后，白名单用户可在 Slack 私聊或 `@Bot` 发起多轮对话、切换 Agent、中断任务并点击 Block Kit 按钮完成审批；非白名单用户消息被安全拦截。
- 所有 Token / Webhook URL 仅存 Electron `safeStorage`，数据库无明文凭据；三库 EF Core 迁移测试与桌面端构建/单测/E2E 全绿。
