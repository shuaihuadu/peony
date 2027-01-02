// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Channels.Slack;

/// <summary>
/// 表示解析后的单条 Slack Socket Mode 帧。
/// </summary>
/// <param name="EnvelopeId">需回发 ACK 的信封标识。</param>
/// <param name="Message">解析出的标准化用户消息；非消息帧时为空。</param>
/// <param name="ApprovalAction">解析出的审批交互动作；非交互帧时为空。</param>
/// <param name="ShouldReconnect">Slack 要求断开并重连时为 <see langword="true"/>。</param>
public sealed record SlackSocketEnvelope(
    string? EnvelopeId,
    InboundChannelMessage? Message,
    InboundApprovalAction? ApprovalAction,
    bool ShouldReconnect);
