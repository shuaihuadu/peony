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

/// <summary>
/// 表示按智能体或模型维度聚合的 Token 用量明细项。
/// </summary>
/// <param name="Key">维度键值（智能体 ID 或模型名称）。</param>
/// <param name="RunCount">总轮次数。</param>
/// <param name="ReportedRunCount">上报了 Token 用量的轮次数。</param>
/// <param name="InputTokens">累计输入 Token 数。</param>
/// <param name="OutputTokens">累计输出 Token 数。</param>
/// <param name="CachedInputTokens">累计缓存命中输入 Token 数。</param>
/// <param name="TotalTokens">累计总 Token 数。</param>
public sealed record UsageBreakdownItem(
    string Key,
    int RunCount,
    int ReportedRunCount,
    long InputTokens,
    long OutputTokens,
    long CachedInputTokens,
    long TotalTokens);

/// <summary>
/// 表示按日聚合的 Token 用量点位。
/// </summary>
/// <param name="Date">日期字符串（<c>yyyy-MM-dd</c>，UTC）。</param>
/// <param name="RunCount">当日轮次数。</param>
/// <param name="TotalTokens">当日累计总 Token 数。</param>
public sealed record UsageDailyPoint(
    string Date,
    int RunCount,
    long TotalTokens);

/// <summary>
/// 表示指定时间范围内的全局 Token 用量统计汇总。
/// </summary>
/// <param name="Days">查询窗口天数；为空表示全部历史。</param>
/// <param name="RunCount">总对话轮次数。</param>
/// <param name="ReportedRunCount">包含有效 Token 用量的轮次数。</param>
/// <param name="InputTokens">累计输入 Token 数。</param>
/// <param name="OutputTokens">累计输出 Token 数。</param>
/// <param name="CachedInputTokens">累计缓存命中输入 Token 数。</param>
/// <param name="TotalTokens">累计总 Token 数。</param>
/// <param name="ByAgent">按智能体维度的明细（按总 Token 降序）。</param>
/// <param name="ByModel">按模型维度的明细（按总 Token 降序）。</param>
/// <param name="Daily">按日趋势序列（按日期升序）。</param>
public sealed record UsageSummary(
    int? Days,
    int RunCount,
    int ReportedRunCount,
    long InputTokens,
    long OutputTokens,
    long CachedInputTokens,
    long TotalTokens,
    IReadOnlyList<UsageBreakdownItem> ByAgent,
    IReadOnlyList<UsageBreakdownItem> ByModel,
    IReadOnlyList<UsageDailyPoint> Daily);
