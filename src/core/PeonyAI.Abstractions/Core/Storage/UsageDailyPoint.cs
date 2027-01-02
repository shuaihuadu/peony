// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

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
