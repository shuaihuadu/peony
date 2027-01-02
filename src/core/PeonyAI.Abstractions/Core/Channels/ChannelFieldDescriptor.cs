// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述消息通道插件配置表单中的单个字段元数据（支持普通字段与加密凭据字段）。
/// </summary>
/// <param name="Key">字段键名（普通字段存入 <c>Options</c>，密钥字段存入系统安全存储）。</param>
/// <param name="LabelZh">简体中文展示名称。</param>
/// <param name="LabelEn">英文展示名称。</param>
/// <param name="Placeholder">输入占位示例。</param>
/// <param name="IsSecret">是否为敏感凭据（仅存系统安全存储，不落数据库）。</param>
/// <param name="RequiredForOutbound">单向推送模式下是否必填。</param>
/// <param name="RequiredForBidirectional">双向操控模式下是否必填。</param>
/// <param name="DescriptionZh">简体中文字段说明。</param>
/// <param name="DescriptionEn">英文字段说明。</param>
public sealed record ChannelFieldDescriptor(
    string Key,
    string LabelZh,
    string LabelEn,
    string? Placeholder = null,
    bool IsSecret = false,
    bool RequiredForOutbound = false,
    bool RequiredForBidirectional = false,
    string? DescriptionZh = null,
    string? DescriptionEn = null);
