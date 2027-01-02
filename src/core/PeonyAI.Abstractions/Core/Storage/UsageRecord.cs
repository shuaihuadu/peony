// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示单轮对话执行完成后落盘的 Token 用量投影记录（与任务生命周期解耦，删除对话不丢失历史统计）。
/// </summary>
/// <param name="Id">记录唯一标识。</param>
/// <param name="TaskId">关联的任务标识（非强外键，任务删除后仍保留历史用量）。</param>
/// <param name="AgentId">执行的智能体标识。</param>
/// <param name="ModelId">实际使用或请求的模型标识；未知时为空。</param>
/// <param name="InputTokens">输入 Token 数（含缓存命中）；未上报时为空。</param>
/// <param name="OutputTokens">输出 Token 数；未上报时为空。</param>
/// <param name="CachedInputTokens">缓存命中输入 Token 数；未上报时为空。</param>
/// <param name="TotalTokens">总 Token 数；未上报时为空。</param>
/// <param name="DurationMilliseconds">本轮耗时（毫秒）。</param>
/// <param name="RecordedAt">记录时间（UTC）。</param>
public sealed record UsageRecord(
    Guid Id,
    Guid TaskId,
    string AgentId,
    string? ModelId,
    long? InputTokens,
    long? OutputTokens,
    long? CachedInputTokens,
    long? TotalTokens,
    long DurationMilliseconds,
    DateTimeOffset RecordedAt);
