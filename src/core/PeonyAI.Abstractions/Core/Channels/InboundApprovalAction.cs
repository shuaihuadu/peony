// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示用户在外部消息平台点击审批交互按钮后回传的审批决策。
/// </summary>
/// <param name="ChannelId">所属通道标识。</param>
/// <param name="ExternalChatId">外部频道或私聊会话标识。</param>
/// <param name="ExternalThreadId">外部线程标识。</param>
/// <param name="SenderId">点击按钮的用户外部 ID（须通过白名单校验）。</param>
/// <param name="ApprovalId">对应的 Peony 审批请求标识。</param>
/// <param name="Action">审批动作。</param>
public sealed record InboundApprovalAction(
    string ChannelId,
    string ExternalChatId,
    string? ExternalThreadId,
    string SenderId,
    Guid ApprovalId,
    ApprovalAction Action);
