// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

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
