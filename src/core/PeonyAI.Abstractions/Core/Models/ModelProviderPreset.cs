// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述模型配置界面中的一个常见厂商预设，选中后可自动填入推荐的平台、协议、地址和默认认证方式。
/// </summary>
/// <param name="Id">获取预设唯一编号。</param>
/// <param name="Name">获取展示给用户的厂商或服务名称。</param>
/// <param name="EndpointType">获取对应的平台端点类型。</param>
/// <param name="ApiFormat">获取推荐的通信协议格式。</param>
/// <param name="AuthenticationMethod">获取推荐的身份认证方式。</param>
/// <param name="BaseUrl">获取预设接口地址；使用官方默认地址时可为 <see langword="null"/>。</param>
/// <param name="DefaultModel">获取示例默认模型名称或部署名。</param>
public sealed record ModelProviderPreset(
    string Id,
    string Name,
    ModelEndpointType EndpointType,
    ModelApiFormat ApiFormat,
    ModelAuthenticationMethod AuthenticationMethod,
    string? BaseUrl,
    string DefaultModel);
