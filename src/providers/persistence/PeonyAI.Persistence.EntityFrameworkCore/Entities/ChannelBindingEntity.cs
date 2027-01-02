// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

/// <summary>表示外部聊天会话/线程与 Peony 本地任务的映射关系。</summary>
[Comment("消息通道会话绑定")]
internal sealed class ChannelBindingEntity
{
    /// <summary>获取或设置绑定唯一标识。</summary>
    [Key, Comment("绑定标识")]
    public Guid Id { get; set; }

    /// <summary>获取或设置所属消息通道标识。</summary>
    [Required, MaxLength(128), Comment("所属通道标识")]
    public required string ChannelId { get; set; }

    /// <summary>获取或设置外部频道或私聊会话标识。</summary>
    [Required, MaxLength(256), Comment("外部会话标识")]
    public required string ExternalChatId { get; set; }

    /// <summary>获取或设置外部线程标识；无线程时为空字符串。</summary>
    [Required, MaxLength(256), Comment("外部线程标识")]
    public required string ExternalThreadId { get; set; }

    /// <summary>获取或设置映射的 Peony 本地任务标识。</summary>
    [Comment("关联任务标识")]
    public Guid TaskId { get; set; }

    /// <summary>获取或设置当前会话绑定的智能体标识。</summary>
    [Required, MaxLength(128), Comment("当前智能体标识")]
    public required string AgentId { get; set; }

    /// <summary>获取或设置最近活跃时间（UTC）。</summary>
    [Comment("更新时间")]
    public DateTimeOffset UpdatedAt { get; set; }
}
