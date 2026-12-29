// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述一种平台端点类型所支持的协议、认证方式、地址规则与扩展字段定义。
/// </summary>
/// <param name="EndpointType">获取平台端点类型。</param>
/// <param name="SupportedFormats">获取该平台允许使用的接口协议列表。</param>
/// <param name="SupportedAuthenticationMethods">获取该平台允许使用的认证方式列表。</param>
/// <param name="DefaultAuthenticationMethod">获取新建配置时默认选中的认证方式。</param>
/// <param name="RequiresEndpointUrl">获取是否必须由用户填写接口地址。</param>
/// <param name="EndpointPlaceholder">获取接口地址输入框的示例占位文本。</param>
/// <param name="Fields">获取该平台所需的非敏感扩展字段与密钥字段定义。</param>
public sealed record ModelProviderEndpointDescriptor(
    ModelEndpointType EndpointType,
    IReadOnlyList<ModelApiFormat> SupportedFormats,
    IReadOnlyList<ModelAuthenticationMethod> SupportedAuthenticationMethods,
    ModelAuthenticationMethod DefaultAuthenticationMethod,
    bool RequiresEndpointUrl,
    string EndpointPlaceholder,
    IReadOnlyList<ModelProviderFieldDescriptor> Fields);
