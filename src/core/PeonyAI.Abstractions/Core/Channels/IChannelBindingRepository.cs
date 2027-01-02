// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 持久化外部会话/线程与 Peony 本地任务映射的仓储契约。
/// </summary>
public interface IChannelBindingRepository
{
    /// <summary>按通道、外部会话与线程查找已有任务绑定。</summary>
    Task<ChannelBinding?> FindBindingAsync(string channelId, string externalChatId, string externalThreadId, CancellationToken cancellationToken = default);

    /// <summary>新增或更新外部会话与本地任务的绑定关系。</summary>
    Task<ChannelBinding> UpsertBindingAsync(ChannelBinding binding, CancellationToken cancellationToken = default);

    /// <summary>删除指定外部会话/线程的任务绑定（如用户发送 <c>/new</c> 开启新会话）。</summary>
    Task<bool> DeleteBindingAsync(string channelId, string externalChatId, string externalThreadId, CancellationToken cancellationToken = default);
}
