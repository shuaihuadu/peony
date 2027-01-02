// Copyright (c) ShuaiHua Du. All rights reserved.

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace PeonyAI;

/// <summary>
/// 为智能体适配器提供统一的后台流式执行骨架，集中处理可用性检查、事件通道关闭和取消时的资源回收。
/// </summary>
public static class AgentStreamRunner
{
    /// <summary>
    /// 先检查智能体在本机是否可用；不可用时直接返回失败事件，可用时启动后台流式执行并持续推送事件。
    /// </summary>
    /// <param name="adapter">目标智能体适配器。</param>
    /// <param name="request">任务执行请求。</param>
    /// <param name="unavailableFallbackMessage">当可用性检查未返回具体提示时使用的英文兜底说明。</param>
    /// <param name="executeAsync">负责向通道写入执行事件的后台回调。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按产生顺序推送的统一流式事件序列。</returns>
    public static async IAsyncEnumerable<AgentRunEvent> RunWithAvailabilityCheckAsync(
        IAgentAdapter adapter,
        AgentRunRequest request,
        string unavailableFallbackMessage,
        Func<ChannelWriter<AgentRunEvent>, CancellationToken, Task> executeAsync,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(executeAsync);

        AgentAvailability availability = await adapter.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.IsAvailable)
        {
            yield return new RunFailedEvent("runtime_unavailable", availability.Message ?? unavailableFallbackMessage);
            yield break;
        }

        await foreach (AgentRunEvent evt in StreamAsync(executeAsync, cancellationToken).ConfigureAwait(false))
        {
            yield return evt;
        }
    }

    /// <summary>
    /// 在后台启动事件生产回调，通过无界通道把事件流式转发给调用方，并在结束或取消时确保通道关闭、后台任务回收。
    /// </summary>
    /// <param name="executeAsync">负责向通道写入执行事件的后台回调。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按产生顺序推送的统一流式事件序列。</returns>
    public static async IAsyncEnumerable<AgentRunEvent> StreamAsync(
        Func<ChannelWriter<AgentRunEvent>, CancellationToken, Task> executeAsync,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(executeAsync);

        Channel<AgentRunEvent> channel = Channel.CreateUnbounded<AgentRunEvent>();
        using CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationToken runToken = linkedCancellation.Token;

        Task runTask = Task.Run(
            async () =>
            {
                try
                {
                    await executeAsync(channel.Writer, runToken).ConfigureAwait(false);
                }
                finally
                {
                    channel.Writer.TryComplete();
                }
            },
            CancellationToken.None);

        try
        {
            await foreach (AgentRunEvent evt in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return evt;
            }
        }
        finally
        {
            // 若调用方提前结束枚举，先取消后台执行再等待其清理完毕，防止子进程或句柄泄漏。
            if (!runTask.IsCompleted)
            {
                await linkedCancellation.CancelAsync().ConfigureAwait(false);
            }

            await runTask.ConfigureAwait(false);
        }
    }
}
