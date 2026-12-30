// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// Pi Agent 运行时的环境变量解析策略：通过本地 Anthropic 兼容桥接或直连地址注入模型路由信息。
/// </summary>
/// <param name="secretStore">进程内模型密钥存储。</param>
/// <param name="hostEndpoint">本地宿主监听地址与认证令牌。</param>
public sealed class PiAgentEnvironmentStrategy(
    IModelSecretStore secretStore,
    HostRuntimeEndpoint hostEndpoint) : IAgentEnvironmentStrategy
{
    /// <inheritdoc />
    public bool AutoFallbackToDefaultProvider => true;

    /// <inheritdoc />
    public bool CanHandle(string agentId)
    {
        return string.Equals(agentId, "pi-agent", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string>? BuildEnvironment(ModelProviderConfig provider, AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);

        string effectiveModel = !string.IsNullOrWhiteSpace(request.ModelId)
            ? request.ModelId.Trim()
            : provider.DefaultModel.Trim();
        if (string.IsNullOrWhiteSpace(effectiveModel))
        {
            return null;
        }

        (string baseUrl, string? apiKey) = AnthropicEndpointResolver.Resolve(provider, secretStore, hostEndpoint);
        Dictionary<string, string> resolved = new(StringComparer.Ordinal)
        {
            ["PEONYAI_PI_MODEL"] = effectiveModel,
            ["PEONYAI_PI_BASE_URL"] = baseUrl,
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            resolved["PEONYAI_PI_API_KEY"] = apiKey;
        }

        return resolved;
    }
}
