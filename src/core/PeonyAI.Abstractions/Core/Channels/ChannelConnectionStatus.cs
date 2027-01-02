// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述某条消息通道当前的运行时连接状态。
/// </summary>
/// <param name="ChannelId">通道标识。</param>
/// <param name="ProviderType">提供方类型。</param>
/// <param name="State">连接状态（<c>disabled</c> / <c>outbound_only</c> / <c>connecting</c> / <c>connected</c> / <c>error</c>）。</param>
/// <param name="Message">状态说明或最近一次错误摘要（已脱敏）。</param>
/// <param name="UpdatedAt">状态更新时间（UTC）。</param>
public sealed record ChannelConnectionStatus(
    string ChannelId,
    string ProviderType,
    string State,
    string? Message,
    DateTimeOffset UpdatedAt);
