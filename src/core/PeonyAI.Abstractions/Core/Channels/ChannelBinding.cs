// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示外部聊天会话/线程与 Peony 本地任务的持久化映射关系。
/// </summary>
/// <param name="Id">绑定唯一标识。</param>
/// <param name="ChannelId">所属消息通道标识。</param>
/// <param name="ExternalChatId">外部频道或私聊会话标识。</param>
/// <param name="ExternalThreadId">外部线程标识（主消息时间戳或线程 ID）；无线程时为空字符串。</param>
/// <param name="TaskId">映射的 Peony 本地任务标识。</param>
/// <param name="AgentId">当前绑定的智能体标识。</param>
/// <param name="UpdatedAt">最近活跃时间（UTC）。</param>
public sealed record ChannelBinding(
    Guid Id,
    string ChannelId,
    string ExternalChatId,
    string ExternalThreadId,
    Guid TaskId,
    string AgentId,
    DateTimeOffset UpdatedAt);
