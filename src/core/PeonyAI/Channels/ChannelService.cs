// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示对外暴露的消息通道视图（包含非敏感配置、已配置的密钥字段名及实时连接状态，绝不回显密钥值）。
/// </summary>
/// <param name="Config">通道非敏感配置。</param>
/// <param name="ConfiguredSecretKeys">进程内已同步的敏感字段键名列表。</param>
/// <param name="Status">当前连接状态。</param>
public sealed record ChannelView(
    ChannelConfig Config,
    IReadOnlyList<string> ConfiguredSecretKeys,
    ChannelConnectionStatus Status);

/// <summary>
/// 消息通道应用服务：编排目录查询、配置 CRUD、密钥同步、测试推送与长连接热重载。
/// </summary>
public sealed class ChannelService(
    IChannelRepository repository,
    ChannelRegistry registry,
    IChannelSecretStore secretStore,
    OutboundNotificationDispatcher dispatcher,
    ChannelConnectionHostedService connectionService)
{
    /// <summary>获取全部已注册消息通道提供方的元数据目录。</summary>
    public IReadOnlyList<ChannelProviderDescriptor> ListCatalog() => registry.ListCatalog();

    /// <summary>列出全部已配置通道及其已保存密钥字段名和实时连接状态。</summary>
    public async Task<IReadOnlyList<ChannelView>> ListAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ChannelConfig> configs = await repository.ListChannelsAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, ChannelConnectionStatus> statusMap = connectionService
            .ListStatuses()
            .ToDictionary(static s => s.ChannelId, StringComparer.OrdinalIgnoreCase);

        return [.. configs.Select(cfg =>
        {
            ChannelConnectionStatus status = statusMap.TryGetValue(cfg.Id, out ChannelConnectionStatus? found)
                ? found
                : new ChannelConnectionStatus(
                    cfg.Id,
                    cfg.ProviderType,
                    !cfg.Enabled ? "disabled" : cfg.EnableBidirectional ? "connecting" : "outbound_only",
                    null,
                    cfg.UpdatedAt);
            return new ChannelView(cfg, secretStore.ListConfiguredSecretKeys(cfg.Id), status);
        })];
    }

    /// <summary>保存或更新一条消息通道配置并触发长连接热重载。</summary>
    public async Task<OperationResult<ChannelView>> SaveAsync(ChannelConfig channel, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        if (string.IsNullOrWhiteSpace(channel.Name))
        {
            return new(null, PeonyErrors.InvalidChannelConfiguration);
        }

        if (registry.FindProvider(channel.ProviderType) is null)
        {
            return new(null, PeonyErrors.InvalidChannelConfiguration);
        }

        string id = string.IsNullOrWhiteSpace(channel.Id) ? $"ch-{Guid.CreateVersion7():N}" : channel.Id.Trim();
        ChannelConfig saved = await repository.UpsertChannelAsync(channel with { Id = id }, cancellationToken).ConfigureAwait(false);
        await connectionService.ReconcileAsync(cancellationToken).ConfigureAwait(false);

        IReadOnlyList<ChannelView> all = await this.ListAsync(cancellationToken).ConfigureAwait(false);
        ChannelView view = all.First(v => string.Equals(v.Config.Id, saved.Id, StringComparison.OrdinalIgnoreCase));
        return new(view, null);
    }

    /// <summary>更新指定通道的敏感凭据（仅存进程内内存，持久化由 Electron safeStorage 负责）并触发长连接热重载。</summary>
    public async Task<IReadOnlyList<string>> SetSecretsAsync(
        string channelId,
        IReadOnlyDictionary<string, string?> secrets,
        CancellationToken cancellationToken = default)
    {
        secretStore.SetSecrets(channelId, secrets);
        await connectionService.ReconcileAsync(cancellationToken).ConfigureAwait(false);
        return secretStore.ListConfiguredSecretKeys(channelId);
    }

    /// <summary>删除指定消息通道、清理进程内密钥并停止其长连接。</summary>
    public async Task<bool> DeleteAsync(string channelId, CancellationToken cancellationToken = default)
    {
        bool deleted = await repository.DeleteChannelAsync(channelId, cancellationToken).ConfigureAwait(false);
        secretStore.ClearChannel(channelId);
        await connectionService.ReconcileAsync(cancellationToken).ConfigureAwait(false);
        return deleted;
    }

    /// <summary>向指定消息通道发送一条测试通知。</summary>
    public Task<ChannelSendResult> SendTestAsync(string channelId, CancellationToken cancellationToken = default) =>
        dispatcher.SendToChannelAsync(
            channelId,
            new OutboundNotificationMessage(
                "Peony AI 连接测试",
                "这是一条来自 Peony AI 桌面端的测试消息，说明出站通知通道已配置成功。",
                "success"),
            cancellationToken);
}
