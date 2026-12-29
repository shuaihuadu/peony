// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>组合端点规则、显式认证与进程内凭据。</summary>
/// <param name="secretStore">进程内凭据存储。</param>
/// <param name="strategies">独立注册的认证策略。</param>
public sealed class ModelConnectionResolver(IModelSecretStore secretStore, IEnumerable<IModelAuthenticationStrategy> strategies)
{
    private readonly IReadOnlyDictionary<ModelAuthenticationMethod, IModelAuthenticationStrategy> _strategies = strategies.ToDictionary(strategy => strategy.AuthenticationMethod);

    /// <summary>
    /// 组合平台端点规则、认证策略与进程内密钥，生成本次请求使用的连接上下文。
    /// </summary>
    /// <param name="config">非敏感的模型提供方配置。</param>
    /// <returns>供协议客户端使用的进程内连接上下文。</returns>
    public ModelConnectionContext Resolve(ModelProviderConfig config)
    {
        ChatClientFactory.ValidateConfiguration(config);
        if (!this._strategies.TryGetValue(config.AuthenticationMethod, out IModelAuthenticationStrategy? strategy))
        {
            throw new NotSupportedException($"Authentication strategy is not registered: {config.AuthenticationMethod}.");
        }

        if (!ModelEndpointRuleRegistry.TryGet(config.EndpointType, out IModelEndpointRule rule))
        {
            throw new NotSupportedException($"Endpoint rule is not registered: {config.EndpointType}.");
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
