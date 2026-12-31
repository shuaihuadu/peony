// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PeonyAI;

/// <summary>
/// 负责将定时任务执行结果或测试通知分发到指定消息通道的出站发送器。
/// </summary>
/// <param name="channelRepository">通道配置仓储。</param>
/// <param name="channelRegistry">通道插件注册表。</param>
/// <param name="secretStore">进程内通道凭据存储。</param>
/// <param name="logger">运行日志。</param>
public sealed class OutboundNotificationDispatcher(
    IChannelRepository channelRepository,
    ChannelRegistry channelRegistry,
    IChannelSecretStore secretStore,
    ILogger<OutboundNotificationDispatcher>? logger = null)
{
    private readonly ILogger<OutboundNotificationDispatcher> _logger = logger ?? NullLogger<OutboundNotificationDispatcher>.Instance;

    /// <summary>
    /// 判断指定定时任务的执行结果是否满足其配置的通知触发条件。
    /// </summary>
    /// <param name="condition">触发条件。</param>
    /// <param name="runStatus">执行状态（<c>success</c> / <c>failed</c> / <c>cancelled</c>）。</param>
    /// <returns>满足条件返回 <see langword="true"/>。</returns>
    public static bool ShouldNotify(ScheduleNotifyCondition condition, string runStatus) =>
        condition switch
        {
            ScheduleNotifyCondition.Always => true,
            ScheduleNotifyCondition.OnSuccess => string.Equals(runStatus, "success", StringComparison.OrdinalIgnoreCase),
            ScheduleNotifyCondition.OnFailure => !string.Equals(runStatus, "success", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

    /// <summary>
    /// 在定时任务执行结束后，向计划绑定的全部已启用消息通道发送结果摘要（任何单通道失败均不影响其他通道或任务落盘）。
    /// </summary>
    /// <param name="schedule">定时计划定义。</param>
    /// <param name="run">本次执行结果记录。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task DispatchScheduleResultAsync(
        ScheduleDefinition schedule,
        ScheduleRunRecord run,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(run);

        if (schedule.NotificationChannelIds is null
            || schedule.NotificationChannelIds.Count == 0
            || !ShouldNotify(schedule.NotifyOn, run.Status))
        {
            return;
        }

        bool succeeded = string.Equals(run.Status, "success", StringComparison.OrdinalIgnoreCase);
        OutboundNotificationMessage message = new(
            Title: succeeded ? $"定时任务完成：{schedule.Name}" : $"定时任务异常：{schedule.Name}",
            Body: $"状态：{run.Status}\n智能体：{schedule.AgentId}\n摘要：{run.Summary}",
            Severity: succeeded ? "success" : "error");

        foreach (string channelId in schedule.NotificationChannelIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(channelId))
            {
                continue;
            }

            try
            {
                ChannelSendResult result = await this.SendToChannelAsync(channelId, message, cancellationToken).ConfigureAwait(false);
                if (!result.Succeeded)
                {
                    this._logger.LogWarning("Outbound notification failed for channel {ChannelId}: {Reason}.", channelId, result.Message);
                }
            }
            catch (Exception ex)
            {
                this._logger.LogWarning("Outbound notification threw for channel {ChannelId}: {ErrorType}.", channelId, ex.GetType().Name);
            }
        }
    }

    /// <summary>
    /// 向指定通道发送一条标准化消息（用于定时任务推送或用户点击“发送测试消息”）。
    /// </summary>
    /// <param name="channelId">目标通道标识。</param>
    /// <param name="message">待发送消息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>发送结果。</returns>
    public async Task<ChannelSendResult> SendToChannelAsync(
        string channelId,
        OutboundNotificationMessage message,
        CancellationToken cancellationToken = default)
    {
        ChannelConfig? channel = await channelRepository.GetChannelAsync(channelId, cancellationToken).ConfigureAwait(false);
        if (channel is null)
        {
            return new ChannelSendResult(false, $"Channel '{channelId}' not found.");
        }

        if (!channel.Enabled)
        {
            return new ChannelSendResult(false, $"Channel '{channel.Name}' is disabled.");
        }

        IChannelProvider? provider = channelRegistry.FindProvider(channel.ProviderType);
        if (provider?.OutboundSender is null)
        {
            return new ChannelSendResult(false, $"Provider '{channel.ProviderType}' does not support outbound notifications.");
        }

        IReadOnlyDictionary<string, string> secrets = secretStore.GetSecrets(channel.Id);
        return await provider.OutboundSender.SendAsync(channel, secrets, message, cancellationToken).ConfigureAwait(false);
    }
}
