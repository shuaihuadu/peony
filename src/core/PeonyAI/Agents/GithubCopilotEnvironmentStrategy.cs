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
    /// <inheritdoc />
    public bool CanHandle(string agentId) =>
        string.Equals(agentId, "github-copilot", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string>? BuildEnvironment(ModelProviderConfig provider, AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);

        (string baseUrl, string? apiKey) = AnthropicEndpointResolver.Resolve(provider, secretStore, hostEndpoint);
        Dictionary<string, string> resolved = new(StringComparer.Ordinal)
        {
            ["PEONYAI_COPILOT_BASE_URL"] = baseUrl,
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            resolved["PEONYAI_COPILOT_API_KEY"] = apiKey;
        }

        return resolved;
    }
}
