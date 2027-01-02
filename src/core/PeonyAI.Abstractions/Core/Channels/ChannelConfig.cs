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
