// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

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
