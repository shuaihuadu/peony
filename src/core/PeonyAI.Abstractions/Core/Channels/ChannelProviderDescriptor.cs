// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述一个可插拔消息通道提供方的元数据与字段定义。
/// </summary>
/// <param name="ProviderType">提供方唯一类型标识（如 <c>slack</c>、<c>feishu</c>、<c>dingtalk</c>、<c>wecom</c>）。</param>
/// <param name="DisplayName">展示名称（如 <c>Slack</c>）。</param>
/// <param name="DescriptionZh">简体中文简介。</param>
/// <param name="DescriptionEn">英文简介。</param>
/// <param name="Capabilities">该提供方支持的能力集合。</param>
/// <param name="Fields">配置表单字段元数据列表。</param>
public sealed record ChannelProviderDescriptor(
    string ProviderType,
    string DisplayName,
    string DescriptionZh,
    string DescriptionEn,
    ChannelCapabilities Capabilities,
    IReadOnlyList<ChannelFieldDescriptor> Fields);
