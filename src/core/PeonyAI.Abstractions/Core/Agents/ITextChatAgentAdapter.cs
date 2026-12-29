// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.AI;

namespace PeonyAI;

/// <summary>
/// 表示智能体支持不绑定工作文件夹的纯文本对话，以及不调用任何本地工具的文本重新生成。
/// </summary>
public interface ITextChatAgentAdapter
{
    /// <summary>
    /// 按给定对话历史生成纯文本流式回复，不启用文件、命令或外部工具。
    /// </summary>
    /// <param name="providerId">模型提供方编号；为 <see langword="null"/> 时使用默认已启用的提供方。</param>
    /// <param name="requestedModel">模型名称；为空时使用提供方的默认模型。</param>
    /// <param name="conversation">按时间顺序排列的纯文本对话消息列表。</param>
    /// <param name="reasoningEffort">可选的推理深度；为空时使用模型默认设置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>异步流式执行事件序列。</returns>
    IAsyncEnumerable<AgentRunEvent> RunTextAsync(
        string? providerId,
        string? requestedModel,
        IReadOnlyList<ChatMessage> conversation,
        AgentReasoningEffort? reasoningEffort = null,
        CancellationToken cancellationToken = default);
}
