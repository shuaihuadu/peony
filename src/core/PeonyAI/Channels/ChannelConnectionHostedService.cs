// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PeonyAI;

/// <summary>
/// 托管所有已启用双向长连接消息通道的生命周期（应用启动时自动拉起、配置或密钥变更时热重载、退出时优雅关闭）。
/// </summary>
public sealed class ChannelConnectionHostedService(
    IChannelRepository channelRepository,
    ChannelRegistry channelRegistry,
    IChannelSecretStore secretStore,
    ChannelSessionRouter router,
    ILogger<ChannelConnectionHostedService>? logger = null) : IHostedService, IDisposable
{
    private readonly ILogger<ChannelConnectionHostedService> _logger = logger ?? NullLogger<ChannelConnectionHostedService>.Instance;
    private readonly ConcurrentDictionary<string, RunningChannel> _running = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ChannelConnectionStatus> _statuses = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _reconcileGate = new(1, 1);
    private CancellationTokenSource? _hostCts;

    /// <summary>
    /// 获取所有通道当前的运行时连接状态快照。
    /// </summary>
    public IReadOnlyList<ChannelConnectionStatus> ListStatuses() => [.. this._statuses.Values];

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        this._hostCts = new CancellationTokenSource();
        await this.ReconcileAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (this._hostCts is not null)
        {
            await this._hostCts.CancelAsync().ConfigureAwait(false);
        }

        List<Task> stopping = [];
        foreach (string channelId in this._running.Keys.ToArray())
        {
            if (this._running.TryRemove(channelId, out RunningChannel? active))
            {
                stopping.Add(active.StopAsync());
            }
        }

        await Task.WhenAll(stopping).ConfigureAwait(false);
    }

    /// <summary>
    /// 根据最新通道配置与进程内凭据，热重载需要启动、重启或停止的双向长连接通道。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task ReconcileAsync(CancellationToken cancellationToken = default)
    {
        await this._reconcileGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            IReadOnlyList<ChannelConfig> configured = await channelRepository.ListChannelsAsync(cancellationToken).ConfigureAwait(false);
            HashSet<string> activeIds = new(StringComparer.OrdinalIgnoreCase);

            foreach (ChannelConfig channel in configured)
            {
                activeIds.Add(channel.Id);
                IChannelProvider? provider = channelRegistry.FindProvider(channel.ProviderType);
                if (!channel.Enabled)
                {
                    await this.StopChannelLockedAsync(channel.Id).ConfigureAwait(false);
                    this._statuses[channel.Id] = new ChannelConnectionStatus(channel.Id, channel.ProviderType, "disabled", null, DateTimeOffset.UtcNow);
                    continue;
                }

                if (!channel.EnableBidirectional || provider?.BidirectionalHost is null)
                {
                    await this.StopChannelLockedAsync(channel.Id).ConfigureAwait(false);
                    this._statuses[channel.Id] = new ChannelConnectionStatus(channel.Id, channel.ProviderType, "outbound_only", null, DateTimeOffset.UtcNow);
                    continue;
                }

                IReadOnlyDictionary<string, string> secrets = secretStore.GetSecrets(channel.Id);
                string fingerprint = BuildFingerprint(channel, secrets);
                if (this._running.TryGetValue(channel.Id, out RunningChannel? current) && current.Fingerprint == fingerprint)
                {
                    continue;
                }

                await this.StopChannelLockedAsync(channel.Id).ConfigureAwait(false);
                this.StartChannelLocked(channel, provider.BidirectionalHost, secrets, fingerprint);
            }

            foreach (string existingId in this._running.Keys.ToArray())
            {
                if (!activeIds.Contains(existingId))
                {
                    await this.StopChannelLockedAsync(existingId).ConfigureAwait(false);
                    this._statuses.TryRemove(existingId, out _);
                }
            }
        }
        finally
        {
            this._reconcileGate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this._hostCts?.Dispose();
        this._reconcileGate.Dispose();
    }

    private void StartChannelLocked(
        ChannelConfig channel,
        IBidirectionalChannelHost host,
        IReadOnlyDictionary<string, string> secrets,
        string fingerprint)
    {
        CancellationToken parentToken = this._hostCts?.Token ?? CancellationToken.None;
#pragma warning disable CA2000 // RunningChannel owns and disposes cts in StopAsync.
        CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(parentToken);
#pragma warning restore CA2000
        this._statuses[channel.Id] = new ChannelConnectionStatus(channel.Id, channel.ProviderType, "connecting", null, DateTimeOffset.UtcNow);

        Task runner = Task.Run(async () =>
        {
            try
            {
                await host.RunAsync(
                    channel,
                    secrets,
                    (msg, ct) => router.HandleInboundMessageAsync(msg, ct),
                    (act, ct) => router.HandleApprovalActionAsync(act, ct),
                    status => this._statuses[channel.Id] = status,
                    cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                // Graceful stop.
            }
            catch (Exception ex)
            {
                this._logger.LogWarning("Bidirectional channel {ChannelId} ({Provider}) stopped unexpectedly: {ErrorType}.", channel.Id, channel.ProviderType, ex.GetType().Name);
                this._statuses[channel.Id] = new ChannelConnectionStatus(channel.Id, channel.ProviderType, "error", ex.Message, DateTimeOffset.UtcNow);
            }
        }, CancellationToken.None);

        this._running[channel.Id] = new RunningChannel(fingerprint, cts, runner);
    }

    private async Task StopChannelLockedAsync(string channelId)
    {
        if (this._running.TryRemove(channelId, out RunningChannel? existing))
        {
            await existing.StopAsync().ConfigureAwait(false);
        }
    }

    private static string BuildFingerprint(ChannelConfig channel, IReadOnlyDictionary<string, string> secrets)
    {
        StringBuilder sb = new();
        sb.Append(channel.ProviderType).Append('|')
            .Append(channel.Enabled).Append('|')
            .Append(channel.EnableBidirectional).Append('|')
            .Append(channel.UpdatedAt.UtcTicks);
        foreach (KeyValuePair<string, string> kv in secrets.OrderBy(static k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append('|').Append(kv.Key).Append('=').Append(kv.Value.GetHashCode(StringComparison.Ordinal));
        }

        return sb.ToString();
    }

    private sealed class RunningChannel(string fingerprint, CancellationTokenSource cts, Task runner)
    {
        public string Fingerprint => fingerprint;

        public async Task StopAsync()
        {
            try
            {
                await cts.CancelAsync().ConfigureAwait(false);
                await runner.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Ignore timeout/cancellation during teardown.
            }
            finally
            {
                cts.Dispose();
            }
        }
    }
}
