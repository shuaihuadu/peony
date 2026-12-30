// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// GitHub Copilot 运行时的环境变量解析策略：当用户显式选用 Peony AI 模型时，通过本地 Anthropic 兼容桥接注入自定义模型提供方信息。
/// </summary>
/// <param name="secretStore">进程内模型密钥存储。</param>
/// <param name="hostEndpoint">本地宿主监听地址与认证令牌。</param>
public sealed class GithubCopilotEnvironmentStrategy(
    IModelSecretStore secretStore,
    HostRuntimeEndpoint hostEndpoint) : IAgentEnvironmentStrategy
{
    private const string LocalBridgeFallbackApiKey = "peony-local-bridge";

    /// <inheritdoc />
    public bool CanHandle(string agentId) =>
        string.Equals(agentId, "github-copilot", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string>? BuildEnvironment(ModelProviderConfig provider, AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);

        Dictionary<string, string> resolved = new(StringComparer.Ordinal);
        if (provider.ApiFormat == ModelApiFormat.AnthropicMessages
            && provider.EndpointType != ModelEndpointType.Azure)
        {
            resolved["PEONYAI_COPILOT_BASE_URL"] = ClaudeMessagesChatClientProvider.NormalizeAnthropicBaseUrl(provider.BaseUrl);
            string? apiKey = secretStore.GetSecret(provider.Id);
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                resolved["PEONYAI_COPILOT_API_KEY"] = apiKey;
            }
        }
        else
        {
            string hostBase = hostEndpoint.BaseUrl.Trim().TrimEnd('/');
            resolved["PEONYAI_COPILOT_BASE_URL"] = $"{hostBase}/compat/anthropic/{Uri.EscapeDataString(provider.Id)}";
            resolved["PEONYAI_COPILOT_API_KEY"] = !string.IsNullOrWhiteSpace(hostEndpoint.HostToken)
                ? hostEndpoint.HostToken
                : LocalBridgeFallbackApiKey;
        }

        return resolved;
    }
}
