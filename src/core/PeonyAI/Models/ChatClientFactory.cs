// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 根据模型提供方配置通过 <see cref="IChatClientProvider"/> 策略注册表创建统一的 <see cref="IChatClient"/>。
/// </summary>
/// <param name="connectionResolver">独立的连接和认证解析器。</param>
/// <param name="providers">显式注册的模型协议策略。</param>
public sealed class ChatClientFactory(ModelConnectionResolver connectionResolver, IEnumerable<IChatClientProvider> providers)
{
    private readonly Dictionary<ModelApiFormat, IChatClientProvider> _providers = providers.ToDictionary(provider => provider.ApiFormat);

    /// <summary>
    /// 校验提供方与显式认证配置。
    /// </summary>
    /// <param name="config">待校验的非敏感配置。</param>
    public static void ValidateConfiguration(ModelProviderConfig config)
    {
        if (GetConfigurationError(config) is { } failure)
        {
            throw new ArgumentException(failure.Message, nameof(config));
        }
    }

    internal static (ErrorDescriptor Error, string Message)? GetConfigurationError(ModelProviderConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (!Enum.IsDefined(config.ApiFormat)
            || !Enum.IsDefined(config.EndpointType)
            || !Enum.IsDefined(config.AuthenticationMethod)
            || !ModelEndpointRuleRegistry.TryGet(config.EndpointType, out IModelEndpointRule rule))
        {
            return (PeonyErrors.UnsupportedModelProvider, "Unsupported provider type or authentication method.");
        }

        return rule.Validate(config);
    }

    /// <summary>
    /// 清除指定提供方在所有策略中的客户端与令牌缓存引用。
    /// </summary>
    /// <param name="providerId">提供方标识。</param>
    public void InvalidateProvider(string providerId)
    {
        connectionResolver.Invalidate(providerId);
    }

    /// <summary>
    /// 按指定模型提供方配置构建 <see cref="IChatClient"/>。
    /// </summary>
    /// <param name="config">模型提供方配置。</param>
    /// <param name="overrideModelId">可选覆盖模型名称。</param>
    /// <returns>统一对话客户端实例。</returns>
    public IChatClient CreateClient(ModelProviderConfig config, string? overrideModelId = null)
    {
        ValidateConfiguration(config);

        string modelId = string.IsNullOrWhiteSpace(overrideModelId) ? config.DefaultModel : overrideModelId.Trim();
        if (string.IsNullOrWhiteSpace(modelId))
        {
            throw new InvalidOperationException($"Model name is required for provider '{config.Name}'.");
        }

        if (!this._providers.TryGetValue(config.ApiFormat, out IChatClientProvider? provider))
        {
            throw new NotSupportedException($"API format strategy is not registered: {config.ApiFormat}.");
        }

        return provider.CreateClient(connectionResolver.Resolve(config), modelId);
    }

}
