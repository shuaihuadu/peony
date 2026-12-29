// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 汇总全部模型厂商预设与各平台端点能力元数据，供桌面端动态渲染配置表单。
/// </summary>
/// <param name="Presets">获取常见厂商的快捷预设列表。</param>
/// <param name="Endpoints">获取各平台端点支持的协议、认证方式和字段定义。</param>
public sealed record ModelProviderCatalog(
    IReadOnlyList<ModelProviderPreset> Presets,
    IReadOnlyList<ModelProviderEndpointDescriptor> Endpoints);
