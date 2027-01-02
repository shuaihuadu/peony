// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示从外部消息平台接收到的一条标准化用户入站消息。
/// </summary>
/// <param name="ChannelId">所属通道标识。</param>
/// <param name="ExternalChatId">外部频道或私聊会话标识。</param>
/// <param name="ExternalThreadId">外部线程标识；非线程回复时为空。</param>
/// <param name="SenderId">发送者在外部平台的唯一用户 ID（用于白名单鉴权）。</param>
/// <param name="SenderName">发送者展示名。</param>
/// <param name="Text">已清理 @Bot 前缀后的消息纯文本。</param>
/// <param name="ExternalMessageId">外部消息唯一标识（用于去重）。</param>
public sealed record InboundChannelMessage(
    string ChannelId,
    string ExternalChatId,
    string? ExternalThreadId,
    string SenderId,
    string? SenderName,
    string Text,
    string? ExternalMessageId = null);
