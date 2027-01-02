// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>组合端点规则、显式认证与进程内凭据。</summary>
/// <param name="secretStore">进程内凭据存储。</param>
/// <param name="strategies">独立注册的认证策略。</param>
/// <param name="endpointRules">可选的 DI 注册端点规则集合；为空时使用内置默认规则。</param>
public sealed class ModelConnectionResolver(
    IModelSecretStore secretStore,
    IEnumerable<IModelAuthenticationStrategy> strategies,
    IEnumerable<IModelEndpointRule>? endpointRules = null)
{
    private readonly IReadOnlyDictionary<ModelAuthenticationMethod, IModelAuthenticationStrategy> _strategies =
        strategies.ToDictionary(strategy => strategy.AuthenticationMethod);

    private readonly Dictionary<ModelEndpointType, IModelEndpointRule> _endpointRules =
        (endpointRules is not null && endpointRules.Any() ? endpointRules : ModelEndpointRuleRegistry.DefaultRules)
            .GroupBy(static rule => rule.EndpointType)
            .ToDictionary(static g => g.Key, static g => g.Last());

    /// <summary>
    /// 组合平台端点规则、认证策略与进程内密钥，生成本次请求使用的连接上下文。
    /// </summary>
    /// <param name="config">非敏感的模型提供方配置。</param>
    /// <returns>供协议客户端使用的进程内连接上下文。</returns>
    public ModelConnectionContext Resolve(ModelProviderConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (!this._endpointRules.TryGetValue(config.EndpointType, out IModelEndpointRule? rule))
        {
            throw new NotSupportedException($"Endpoint rule is not registered: {config.EndpointType}.");
        }

        if (rule.Validate(config) is { } failure)
        {
            throw new ArgumentException(failure.Message, nameof(config));
        }

        if (!this._strategies.TryGetValue(config.AuthenticationMethod, out IModelAuthenticationStrategy? strategy))
        {
            throw new NotSupportedException($"Authentication strategy is not registered: {config.AuthenticationMethod}.");
        }

        Uri endpoint = rule.ResolveEndpoint(config);
        return new ModelConnectionContext(config, endpoint, strategy.Resolve(config, secretStore.GetSecret(config.Id)));
    }

    /// <summary>失效指定配置的认证缓存。</summary>
    /// <param name="providerId">配置标识。</param>
    public void Invalidate(string providerId)
    {
        foreach (IModelAuthenticationStrategy strategy in this._strategies.Values) { strategy.Invalidate(providerId); }
    }

    internal static string GetApiKeyHeader(ModelProviderConfig config) => config.ApiFormat switch
    {
        ModelApiFormat.AnthropicMessages => "x-api-key",
        ModelApiFormat.GeminiGenerateContent => "x-goog-api-key",
        _ => "Authorization",
    };
}
