// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述某平台或认证方式需要填写的一个扩展字段，用来区分应存入数据库 <c>Options</c> 还是系统安全存储。
/// </summary>
/// <param name="Key">获取字段键名（例如 <c>tenantId</c>、<c>clientId</c>、<c>clientSecret</c>）。</param>
/// <param name="IsSecret">获取该字段是否为敏感密钥；为 <see langword="true"/> 时只走系统加密存储，不写入数据库。</param>
/// <param name="Required">获取该字段是否必填。</param>
/// <param name="AuthenticationMethods">获取适用此字段的认证方式列表；为空表示该端点下始终展示。</param>
public sealed record ModelProviderFieldDescriptor(
    string Key,
    bool IsSecret,
    bool Required,
    IReadOnlyList<ModelAuthenticationMethod> AuthenticationMethods);
