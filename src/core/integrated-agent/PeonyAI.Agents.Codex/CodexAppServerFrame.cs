// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Agents.Codex;

/// <summary>
/// 表示 Codex 协议流中上报的一次 Token 用量快照。
/// </summary>
/// <param name="InputTokens">输入 Token 数。</param>
/// <param name="OutputTokens">输出 Token 数。</param>
/// <param name="CachedInputTokens">缓存命中输入 Token 数。</param>
/// <param name="TotalTokens">总 Token 数。</param>
public sealed record CodexTokenUsageSnapshot(
    long? InputTokens,
    long? OutputTokens,
    long? CachedInputTokens,
    long? TotalTokens);

/// <summary>
/// 表示从 Codex 协议流中解析出的一条消息内容。
/// </summary>
/// <param name="Events">获取转换后的统一执行事件列表，供界面展示对话和进度。</param>
/// <param name="ThreadId">获取 Codex 返回的新对话线程编号；本条消息不包含时为 <see langword="null"/>。</param>
/// <param name="PendingApproval">获取需要用户确认的操作请求；本条消息无需确认时为 <see langword="null"/>。</param>
public sealed record CodexAppServerFrame(
    IReadOnlyList<AgentRunEvent> Events,
    string? ThreadId,
    CodexApprovalPrompt? PendingApproval)
{
    /// <summary>
    /// 获取本条消息携带的 Token 用量快照；无用量信息时为空。
    /// </summary>
    public CodexTokenUsageSnapshot? TokenUsage { get; init; }

    /// <summary>
    /// 获取本条消息解析出的模型标识；未知时为空。
    /// </summary>
    public string? ModelId { get; init; }
}
