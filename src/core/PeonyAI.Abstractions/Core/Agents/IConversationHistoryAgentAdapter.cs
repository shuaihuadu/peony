// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.AI;

namespace PeonyAI;

/// <summary>
/// 表示智能体在工作文件夹内执行时，能够直接接收之前的多轮文本对话历史，而无需依赖外部原生会话续接。
/// </summary>
public interface IConversationHistoryAgentAdapter
{
    /// <summary>
    /// 在绑定文件夹内带上历史对话消息执行本轮任务。
    /// </summary>
    /// <param name="request">本轮任务执行请求。</param>
    /// <param name="conversation">本轮之前的纯文本对话历史。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>异步流式执行事件序列。</returns>
    IAsyncEnumerable<AgentRunEvent> RunWithHistoryAsync(
        AgentRunRequest request,
        IReadOnlyList<ChatMessage> conversation,
        CancellationToken cancellationToken = default);
}
