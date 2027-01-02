// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Channels.Slack;

/// <summary>
/// Slack 消息通道插件提供方，支持单向通知（Incoming Webhook / Bot Web API）与零公网 IP 双向长连接（Socket Mode）及 Block Kit 审批按钮。
/// </summary>
/// <param name="outboundSender">Slack 出站消息发送器。</param>
/// <param name="socketModeHost">Slack Socket Mode 双向长连接宿主。</param>
public sealed class SlackChannelProvider(
    SlackOutboundSender outboundSender,
    SlackSocketModeHost socketModeHost) : IChannelProvider
{
    /// <summary>Slack 提供方类型常量。</summary>
    public const string ProviderTypeId = "slack";

    /// <summary>Incoming Webhook 地址密钥键名。</summary>
    public const string WebhookUrlKey = "webhookUrl";

    /// <summary>Bot User OAuth Token（<c>xoxb-...</c>）密钥键名。</summary>
    public const string BotTokenKey = "botToken";

    /// <summary>App-Level Token（<c>xapp-...</c>，含 <c>connections:write</c> 权限）密钥键名。</summary>
    public const string AppTokenKey = "appToken";

    /// <summary>默认推送目标频道 ID（如 <c>C01234567</c>）选项键名。</summary>
    public const string DefaultChannelIdKey = "defaultChannelId";

    private static readonly ChannelProviderDescriptor descriptorInstance = new(
        ProviderType: ProviderTypeId,
        DisplayName: "Slack",
        DescriptionZh: "支持 Incoming Webhook 定时任务推送，以及基于 Socket Mode（无需公网 IP）的双向智能体对话与 Block Kit 审批确认。",
        DescriptionEn: "Supports Incoming Webhook notifications and zero-public-IP Socket Mode bidirectional agent control with Block Kit approvals.",
        Capabilities: new ChannelCapabilities(
            SupportsOutboundNotification: true,
            SupportsInboundCommands: true,
            SupportsInteractiveApproval: true,
            SupportsThreads: true),
        Fields:
        [
            new ChannelFieldDescriptor(
                Key: WebhookUrlKey,
                LabelZh: "Incoming Webhook URL",
                LabelEn: "Incoming Webhook URL",
                Placeholder: "https://hooks.slack.com/services/T000/B000/XXXX",
                IsSecret: true,
                RequiredForOutbound: false,
                RequiredForBidirectional: false,
                DescriptionZh: "仅用于单向推送定时任务结果（如已配置 Bot Token 与默认频道 ID 则可留空）。",
                DescriptionEn: "For outbound-only notifications (optional when Bot Token and Default Channel ID are set)."),
            new ChannelFieldDescriptor(
                Key: BotTokenKey,
                LabelZh: "Bot Token (xoxb-...)",
                LabelEn: "Bot Token (xoxb-...)",
                Placeholder: "xoxb-...",
                IsSecret: true,
                RequiredForOutbound: false,
                RequiredForBidirectional: true,
                DescriptionZh: "需要 chat:write 权限；启用双向操控或向指定频道推送时必填。",
                DescriptionEn: "Requires chat:write scope; required for bidirectional control or Web API posting."),
            new ChannelFieldDescriptor(
                Key: AppTokenKey,
                LabelZh: "App-Level Token (xapp-...)",
                LabelEn: "App-Level Token (xapp-...)",
                Placeholder: "xapp-1-...",
                IsSecret: true,
                RequiredForOutbound: false,
                RequiredForBidirectional: true,
                DescriptionZh: "需要 connections:write 权限，用于建立零公网 IP 的 Slack Socket Mode 长连接。",
                DescriptionEn: "Requires connections:write scope for Slack Socket Mode WebSocket connection."),
            new ChannelFieldDescriptor(
                Key: DefaultChannelIdKey,
                LabelZh: "默认频道 ID",
                LabelEn: "Default Channel ID",
                Placeholder: "C0123456789",
                IsSecret: false,
                RequiredForOutbound: false,
                RequiredForBidirectional: false,
                DescriptionZh: "使用 Bot Token 推送定时任务通知时的默认目标频道 ID。",
                DescriptionEn: "Default Slack channel ID when posting notifications via Bot Token."),
        ]);

    /// <inheritdoc />
    public ChannelProviderDescriptor Descriptor => descriptorInstance;

    /// <inheritdoc />
    public IOutboundChannelSender OutboundSender => outboundSender;

    /// <inheritdoc />
    public IBidirectionalChannelHost BidirectionalHost => socketModeHost;
}
