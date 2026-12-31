// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

/// <summary>表示一轮对话完成后的 Token 用量投影记录（与任务表无强外键，删除对话后仍保留历史统计）。</summary>
[Comment("对话 Token 用量统计记录")]
internal sealed class UsageRecordEntity
{
    /// <summary>获取或设置用量记录唯一标识。</summary>
    [Key, Comment("用量记录标识")]
    public Guid Id { get; set; }

    /// <summary>获取或设置关联的任务标识。</summary>
    [Comment("关联任务标识")]
    public Guid TaskId { get; set; }

    /// <summary>获取或设置执行本轮对话的智能体标识。</summary>
    [Required, MaxLength(128), Comment("智能体标识")]
    public required string AgentId { get; set; }

    /// <summary>获取或设置实际使用或请求的模型标识。</summary>
    [MaxLength(256), Comment("模型标识")]
    public string? ModelId { get; set; }

    /// <summary>获取或设置输入 Token 数（含缓存命中）；未上报时为空。</summary>
    [Comment("输入 Token 数")]
    public long? InputTokens { get; set; }

    /// <summary>获取或设置输出 Token 数；未上报时为空。</summary>
    [Comment("输出 Token 数")]
    public long? OutputTokens { get; set; }

    /// <summary>获取或设置缓存命中的输入 Token 数；未上报时为空。</summary>
    [Comment("缓存命中输入 Token 数")]
    public long? CachedInputTokens { get; set; }

    /// <summary>获取或设置总 Token 数；未上报时为空。</summary>
    [Comment("总 Token 数")]
    public long? TotalTokens { get; set; }

    /// <summary>获取或设置本轮对话耗时（毫秒）。</summary>
    [Comment("耗时（毫秒）")]
    public long DurationMilliseconds { get; set; }

    /// <summary>获取或设置记录时间（UTC）。</summary>
    [Comment("记录时间")]
    public DateTimeOffset RecordedAt { get; set; }
}
