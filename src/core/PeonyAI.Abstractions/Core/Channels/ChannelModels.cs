// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示用户配置的一条消息通道实例（不包含任何明文密钥，密钥仅存系统安全存储）。
/// </summary>
/// <param name="Id">通道唯一标识。</param>
/// <param name="ProviderType">通道提供方类型（如 <c>slack</c>）。</param>
/// <param name="Name">用户自定义通道名称。</param>
/// <param name="Enabled">是否启用该通道。</param>
/// <param name="EnableBidirectional">是否启用双向长连接操控智能体。</param>
/// <param name="DefaultAgentId">远程消息默认路由到的智能体标识；为空时使用默认 <c>peony</c>。</param>
/// <param name="DefaultFolderId">远程消息默认绑定的工作区文件夹标识；为空时使用系统默认工作区。</param>
/// <param name="ExecutionMode">通过该通道发起任务时的默认协作与权限模式（推荐默认 <see cref="AgentExecutionMode.AskBeforeEdit"/>）。</param>
/// <param name="AllowedUserIds">允许通过该通道操控智能体的外部用户 ID 白名单；为空时拒绝入站操控。</param>
/// <param name="Options">非敏感扩展配置键值字典（如默认频道 ID 等）。</param>
/// <param name="UpdatedAt">最近更新时间（UTC）。</param>
public sealed record ChannelConfig(
    string Id,
    string ProviderType,
    string Name,
    bool Enabled,
    bool EnableBidirectional,
    string? DefaultAgentId,
    Guid? DefaultFolderId,
    AgentExecutionMode ExecutionMode,
    IReadOnlyList<string> AllowedUserIds,
    IReadOnlyDictionary<string, string>? Options,
    DateTimeOffset UpdatedAt);

/// <summary>
/// 表示外部聊天会话/线程与 Peony 本地任务的持久化映射关系。
/// </summary>
/// <param name="Id">绑定唯一标识。</param>
/// <param name="ChannelId">所属消息通道标识。</param>
/// <param name="ExternalChatId">外部频道或私聊会话标识。</param>
/// <param name="ExternalThreadId">外部线程标识（主消息时间戳或线程 ID）；无线程时为空字符串。</param>
/// <param name="TaskId">映射的 Peony 本地任务标识。</param>
/// <param name="AgentId">当前绑定的智能体标识。</param>
/// <param name="UpdatedAt">最近活跃时间（UTC）。</param>
public sealed record ChannelBinding(
    Guid Id,
    string ChannelId,
    string ExternalChatId,
    string ExternalThreadId,
    Guid TaskId,
    string AgentId,
    DateTimeOffset UpdatedAt);

/// <summary>
/// 描述某条消息通道当前的运行时连接状态。
/// </summary>
/// <param name="ChannelId">通道标识。</param>
/// <param name="ProviderType">提供方类型。</param>
/// <param name="State">连接状态（<c>disabled</c> / <c>outbound_only</c> / <c>connecting</c> / <c>connected</c> / <c>error</c>）。</param>
/// <param name="Message">状态说明或最近一次错误摘要（已脱敏）。</param>
/// <param name="UpdatedAt">状态更新时间（UTC）。</param>
public sealed record ChannelConnectionStatus(
    string ChannelId,
    string ProviderType,
    string State,
    string? Message,
    DateTimeOffset UpdatedAt);

/// <summary>
/// 表示一条标准化的出站通知消息（如定时任务结果或测试推送）。
/// </summary>
/// <param name="Title">通知标题。</param>
/// <param name="Body">通知正文（支持基础 Markdown）。</param>
/// <param name="Severity">通知级别（<c>info</c> / <c>success</c> / <c>warning</c> / <c>error</c>）。</param>
/// <param name="TargetChatId">可选的覆盖目标频道/会话 ID；为空时使用通道默认配置。</param>
/// <param name="ThreadId">可选的回复线程 ID。</param>
public sealed record OutboundNotificationMessage(
    string Title,
    string Body,
    string Severity = "info",
    string? TargetChatId = null,
    string? ThreadId = null);

/// <summary>
/// 表示一次出站消息发送的结果。
/// </summary>
/// <param name="Succeeded">是否发送成功。</param>
/// <param name="Message">成功提示或脱敏错误说明。</param>
/// <param name="ExternalMessageId">外部平台返回的消息标识（用于后续更新或线程回复）。</param>
public sealed record ChannelSendResult(
    bool Succeeded,
    string Message,
    string? ExternalMessageId = null);

/// <summary>
/// 表示从外部消息平台接收到的一条标准化用户入站消息。
/// </summary>
/// <param name="ChannelId">所属通道标识。</param>
/// <param name="ExternalChatId">外部频道或私聊会话标识。</param>
/// <param name="ExternalThreadId">外部线程标识；非线程回复时为空。</param>
/// <param name="SenderId">发送者在外部平台的唯一用户 ID（用于白名单鉴权）。</param>
/// <param name="SenderName">发送者展示名。</param>
/// <param name="Text">已清理 @Bot 前缀后的消息纯文本。</param>
/// <param name="ExternalMessageId">外部消息唯一标识（用于去重）。</param>
public sealed record InboundChannelMessage(
    string ChannelId,
    string ExternalChatId,
    string? ExternalThreadId,
    string SenderId,
    string? SenderName,
    string Text,
    string? ExternalMessageId = null);

/// <summary>
/// 表示用户在外部消息平台点击审批交互按钮后回传的审批决策。
/// </summary>
/// <param name="ChannelId">所属通道标识。</param>
/// <param name="ExternalChatId">外部频道或私聊会话标识。</param>
/// <param name="ExternalThreadId">外部线程标识。</param>
/// <param name="SenderId">点击按钮的用户外部 ID（须通过白名单校验）。</param>
/// <param name="ApprovalId">对应的 Peony 审批请求标识。</param>
/// <param name="Action">审批动作。</param>
public sealed record InboundApprovalAction(
    string ChannelId,
    string ExternalChatId,
    string? ExternalThreadId,
    string SenderId,
    Guid ApprovalId,
    ApprovalAction Action);
