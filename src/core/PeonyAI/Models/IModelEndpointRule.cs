// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述一种模型服务平台（端点类型）的能力目录元数据、配置校验规则和请求地址解析规则。
/// </summary>
public interface IModelEndpointRule
{
    /// <summary>
    /// 获取该规则对应的端点类型。
    /// </summary>
    ModelEndpointType EndpointType { get; }

    /// <summary>
    /// 获取供目录与前端表单消费的端点能力描述。
    /// </summary>
    ModelProviderEndpointDescriptor Descriptor { get; }

    /// <summary>
    /// 校验该平台下的接口格式、认证方式、地址和身份参数组合是否合法。
    /// </summary>
    /// <param name="config">待校验的模型提供方配置。</param>
    /// <returns>配置合法返回 <see langword="null"/>；否则返回对应的业务错误码与英文错误说明。</returns>
    (ErrorDescriptor Error, string Message)? Validate(ModelProviderConfig config);

    /// <summary>
    /// 解析该平台实际使用的模型接口根地址。
    /// </summary>
    /// <param name="config">已通过校验的模型提供方配置。</param>
    /// <returns>标准化后的绝对请求地址。</returns>
    Uri ResolveEndpoint(ModelProviderConfig config);
}
