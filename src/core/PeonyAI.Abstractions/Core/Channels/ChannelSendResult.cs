// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示一次出站消息发送的结果。
/// </summary>
/// <param name="Succeeded">是否发送成功。</param>
/// <param name="Message">成功提示或脱敏错误说明。</param>
/// <param name="ExternalMessageId">外部平台返回的消息标识（用于后续更新或线程回复）。</param>
public sealed record ChannelSendResult(
    bool Succeeded,
    string Message,
    string? ExternalMessageId = null);
