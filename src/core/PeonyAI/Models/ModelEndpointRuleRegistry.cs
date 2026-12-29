// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 按端点类型查表分发对应的配置校验与地址解析规则。
/// </summary>
internal static class ModelEndpointRuleRegistry
{
    private static readonly Dictionary<ModelEndpointType, IModelEndpointRule> rules = new IModelEndpointRule[]
    {
        new StandardModelEndpointRule(
            ModelEndpointType.OpenAI,
            "https://api.openai.com/v1/",
            [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.OpenAIResponses],
            allowNoAuthentication: false),
        new StandardModelEndpointRule(
            ModelEndpointType.Anthropic,
            "https://api.anthropic.com/",
            [ModelApiFormat.AnthropicMessages],
            allowNoAuthentication: false),
        new StandardModelEndpointRule(
            ModelEndpointType.Google,
            "https://generativelanguage.googleapis.com/",
            [ModelApiFormat.GeminiGenerateContent],
            allowNoAuthentication: false),
        new StandardModelEndpointRule(
            ModelEndpointType.DeepSeek,
            "https://api.deepseek.com/v1/",
            [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.AnthropicMessages],
            allowNoAuthentication: false),
        new StandardModelEndpointRule(
            ModelEndpointType.Aws,
            null,
            [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.AnthropicMessages],
            allowNoAuthentication: false),
        new StandardModelEndpointRule(
            ModelEndpointType.Custom,
            null,
            [],
            allowNoAuthentication: true),
        new AzureModelEndpointRule(),
    }.ToDictionary(static rule => rule.EndpointType);

    /// <summary>
    /// 尝试按端点类型获取对应的校验与路由规则。
    /// </summary>
    /// <param name="endpointType">端点类型。</param>
    /// <param name="rule">找到的端点规则。</param>
    /// <returns>存在对应规则时返回 <see langword="true"/>。</returns>
    internal static bool TryGet(ModelEndpointType endpointType, out IModelEndpointRule rule) =>
        rules.TryGetValue(endpointType, out rule!);
}
