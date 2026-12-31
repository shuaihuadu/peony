// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

/// <summary>表示一条持久化的消息通道非敏感配置（所有密钥仅存于系统安全存储）。</summary>
[Comment("消息通道配置")]
internal sealed class ChannelEntity
{
    /// <summary>获取或设置通道唯一标识。</summary>
    [Key, Required, MaxLength(128), Comment("通道标识")]
    public required string Id { get; set; }

    /// <summary>获取或设置通道提供方类型（如 slack、feishu、dingtalk、wecom）。</summary>
    [Required, MaxLength(64), Comment("通道提供方类型")]
    public required string ProviderType { get; set; }

    /// <summary>获取或设置用户自定义的通道展示名称。</summary>
    [Required, MaxLength(200), Comment("通道名称")]
    public required string Name { get; set; }

    /// <summary>获取或设置是否启用该通道。</summary>
    [Comment("是否启用")]
    public bool Enabled { get; set; }

    /// <summary>获取或设置是否启用双向长连接操控智能体。</summary>
    [Comment("是否启用双向操控")]
    public bool EnableBidirectional { get; set; }

    /// <summary>获取或设置默认路由到的智能体标识。</summary>
    [MaxLength(128), Comment("默认智能体标识")]
    public string? DefaultAgentId { get; set; }

    /// <summary>获取或设置默认绑定的工作区文件夹标识。</summary>
    [Comment("默认工作目录标识")]
    public Guid? DefaultFolderId { get; set; }

    /// <summary>获取或设置通过该通道发起任务时的默认权限模式。</summary>
    [Comment("默认协作模式")]
    public AgentExecutionMode ExecutionMode { get; set; }

    /// <summary>获取或设置允许操控智能体的外部用户 ID 白名单 JSON 数组。</summary>
    [Required, Comment("允许的用户白名单 JSON")]
    public required string AllowedUserIdsJson { get; set; }

    /// <summary>获取或设置非敏感扩展配置 JSON 对象。</summary>
    [Comment("非敏感扩展选项 JSON")]
    public string? OptionsJson { get; set; }

    /// <summary>获取或设置最近更新时间（UTC）。</summary>
    [Comment("更新时间")]
    public DateTimeOffset UpdatedAt { get; set; }
}
