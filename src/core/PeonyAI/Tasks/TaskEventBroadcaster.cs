// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 管理任务事件的串行落盘与多订阅方实时广播通道，将 SSE 分发职责与任务执行编排解耦。
/// </summary>
/// <param name="events">任务事件持久化存储。</param>
internal sealed class TaskEventBroadcaster(ITaskEventStore events)
{
    private readonly ConcurrentDictionary<Guid, TaskEventDispatch> _dispatchByTask = new();

    /// <summary>
    /// 为指定任务注册一个新的实时事件订阅通道。
    /// </summary>
    /// <param name="taskId">任务标识。</param>
    /// <param name="subscriptionId">订阅唯一标识。</param>
    /// <param name="channel">接收实时事件的通道。</param>
    /// <returns>该任务的订阅集合，便于调用方在结束时清理。</returns>
    public ConcurrentDictionary<Guid, Channel<TaskEventRecord>> RegisterSubscriber(
        Guid taskId,
        Guid subscriptionId,
        Channel<TaskEventRecord> channel)
    {
        ConcurrentDictionary<Guid, Channel<TaskEventRecord>> subscribers = this.GetDispatch(taskId).Subscribers;
        subscribers[subscriptionId] = channel;
        return subscribers;
    }

    /// <summary>
    /// 串行持久化一条任务事件并向当前所有活跃订阅方广播。
    /// </summary>
    /// <param name="taskId">任务标识。</param>
    /// <param name="eventType">事件类型名称。</param>
    /// <param name="payload">事件 JSON 载荷。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task PublishAsync(Guid taskId, string eventType, string payload, CancellationToken cancellationToken)
    {
        TaskEventDispatch dispatch = this.GetDispatch(taskId);
        await dispatch.WriteGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            TaskEventRecord record = await events.AppendTaskEventAsync(taskId, eventType, payload, cancellationToken).ConfigureAwait(false);
            foreach (Channel<TaskEventRecord> channel in dispatch.Subscribers.Values)
            {
                channel.Writer.TryWrite(record);
            }
        }
        finally
        {
            dispatch.WriteGate.Release();
        }
    }

    /// <summary>
    /// 关闭并移除指定任务的全部实时订阅通道（通常在任务删除时调用）。
    /// </summary>
    /// <param name="taskId">任务标识。</param>
    public void CloseSubscriptions(Guid taskId)
    {
        if (this._dispatchByTask.TryRemove(taskId, out TaskEventDispatch? dispatch))
        {
            foreach (Channel<TaskEventRecord> channel in dispatch.Subscribers.Values)
            {
                channel.Writer.TryComplete();
            }
        }
    }

    private TaskEventDispatch GetDispatch(Guid taskId) =>
        this._dispatchByTask.GetOrAdd(taskId, static _ => new TaskEventDispatch());

    private sealed class TaskEventDispatch
    {
        internal ConcurrentDictionary<Guid, Channel<TaskEventRecord>> Subscribers { get; } = new();
        internal SemaphoreSlim WriteGate { get; } = new(1);
    }
}
