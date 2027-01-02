// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>消息通道配置更新请求载荷（不含任何敏感密钥，密钥通过 <c>/secrets</c> 单独同步）。</summary>
/// <param name="Id">可选通道标识；新建时可省略。</param>
/// <param name="ProviderType">通道提供方类型（如 <c>slack</c>）。</param>
/// <param name="Name">通道展示名称。</param>
/// <param name="Enabled">是否启用该通道。</param>
/// <param name="EnableBidirectional">是否启用双向长连接操控智能体。</param>
/// <param name="DefaultAgentId">默认智能体标识。</param>
/// <param name="DefaultFolderId">默认工作目录标识。</param>
/// <param name="ExecutionMode">远程任务默认权限模式。</param>
/// <param name="AllowedUserIds">允许操控智能体的外部用户 ID 白名单。</param>
/// <param name="Options">非敏感扩展选项。</param>
public sealed record SaveChannelRequest(
    string? Id,
    string ProviderType,
    string Name,
    bool Enabled,
    bool EnableBidirectional,
    string? DefaultAgentId,
    Guid? DefaultFolderId,
    AgentExecutionMode ExecutionMode,
    IReadOnlyList<string>? AllowedUserIds,
    IReadOnlyDictionary<string, string>? Options);
