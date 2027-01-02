// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 可插拔消息通道提供方统一入口；每个独立通道项目只需实现本接口并通过 DI 注册即可生效。
/// </summary>
public interface IChannelProvider
{
    /// <summary>获取通道提供方能力与配置表单元数据。</summary>
    ChannelProviderDescriptor Descriptor { get; }

    /// <summary>获取单向出站发送器；不支持出站推送时返回 <see langword="null"/>。</summary>
    IOutboundChannelSender? OutboundSender { get; }

    /// <summary>获取双向长连接宿主；不支持双向操控时返回 <see langword="null"/>。</summary>
    IBidirectionalChannelHost? BidirectionalHost => null;
}
