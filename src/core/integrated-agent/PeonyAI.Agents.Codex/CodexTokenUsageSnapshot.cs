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
