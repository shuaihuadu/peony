// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Channels.Slack;

/// <summary>
/// 提供将 Slack 消息通道插件注册到依赖注入容器的扩展方法。
/// </summary>
public static class SlackServiceCollectionExtensions
{
    /// <summary>
    /// 注册 <see cref="SlackChannelProvider"/>（含出站发送器与 Socket Mode 长连接宿主）。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>更新后的服务集合。</returns>
    public static IServiceCollection AddPeonyAISlack(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHttpClient("slack-channel").ConfigureHttpClient(static client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<SlackOutboundSender>();
        services.AddSingleton<SlackSocketModeHost>();
        services.AddSingleton<IChannelProvider, SlackChannelProvider>();
        return services;
    }
}
