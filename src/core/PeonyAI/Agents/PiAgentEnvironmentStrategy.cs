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
    private const string LocalBridgeFallbackApiKey = "peony-local-bridge";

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

        Dictionary<string, string> resolved = new(StringComparer.Ordinal)
        {
            ["PEONYAI_PI_MODEL"] = effectiveModel,
        };

        if (provider.ApiFormat == ModelApiFormat.AnthropicMessages
            && provider.EndpointType != ModelEndpointType.Azure)
        {
            resolved["PEONYAI_PI_BASE_URL"] = ClaudeMessagesChatClientProvider.NormalizeAnthropicBaseUrl(provider.BaseUrl);
            string? apiKey = secretStore.GetSecret(provider.Id);
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                resolved["PEONYAI_PI_API_KEY"] = apiKey;
            }
        }
        else
        {
            string hostBase = hostEndpoint.BaseUrl.Trim().TrimEnd('/');
            resolved["PEONYAI_PI_BASE_URL"] = $"{hostBase}/compat/anthropic/{Uri.EscapeDataString(provider.Id)}";
            resolved["PEONYAI_PI_API_KEY"] = !string.IsNullOrWhiteSpace(hostEndpoint.HostToken)
                ? hostEndpoint.HostToken
                : LocalBridgeFallbackApiKey;
        }

        return resolved;
    }
}
