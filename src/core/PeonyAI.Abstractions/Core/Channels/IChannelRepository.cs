// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 持久化消息通道配置的仓储契约。
/// </summary>
public interface IChannelRepository
{
    /// <summary>列出全部已配置的消息通道。</summary>
    Task<IReadOnlyList<ChannelConfig>> ListChannelsAsync(CancellationToken cancellationToken = default);

    /// <summary>按标识查询单条消息通道。</summary>
    Task<ChannelConfig?> GetChannelAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>新增或更新一条消息通道配置。</summary>
    Task<ChannelConfig> UpsertChannelAsync(ChannelConfig channel, CancellationToken cancellationToken = default);

    /// <summary>删除指定消息通道及其会话绑定。</summary>
    Task<bool> DeleteChannelAsync(string id, CancellationToken cancellationToken = default);
}
