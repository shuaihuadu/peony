// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// Codex 运行时的环境变量解析策略：当用户显式选用 Peony AI 模型时，将对应的 OpenAI / 兼容端点与凭据注入 <c>codex app-server</c>。
/// </summary>
/// <param name="secretStore">进程内模型密钥存储。</param>
public sealed class CodexEnvironmentStrategy(IModelSecretStore secretStore) : IAgentEnvironmentStrategy
{
    /// <inheritdoc />
    public bool CanHandle(string agentId) =>
        string.Equals(agentId, "codex", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string>? BuildEnvironment(ModelProviderConfig provider, AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);

        if (provider.ApiFormat is not (ModelApiFormat.OpenAIResponses or ModelApiFormat.OpenAIChatCompletions))
        {
            return null;
        }

        string baseUrl = ResolveCodexBaseUrl(provider);
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return null;
        }

        Dictionary<string, string> resolved = new(StringComparer.Ordinal)
        {
            ["PEONYAI_CODEX_BASE_URL"] = baseUrl,
            ["PEONYAI_CODEX_WIRE_API"] = provider.ApiFormat == ModelApiFormat.OpenAIResponses ? "responses" : "chat",
        };

        string effectiveModel = !string.IsNullOrWhiteSpace(request.ModelId)
            ? request.ModelId.Trim()
            : provider.DefaultModel.Trim();
        if (!string.IsNullOrWhiteSpace(effectiveModel))
        {
            resolved["PEONYAI_CODEX_MODEL"] = effectiveModel;
        }

        string? apiKey = secretStore.GetSecret(provider.Id);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            resolved["PEONYAI_CODEX_API_KEY"] = apiKey;
        }

        return resolved;
    }

    private static string ResolveCodexBaseUrl(ModelProviderConfig provider)
    {
        string trimmed = (provider.BaseUrl ?? string.Empty).Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return provider.EndpointType switch
            {
                ModelEndpointType.OpenAI => "https://api.openai.com/v1",
                ModelEndpointType.DeepSeek => "https://api.deepseek.com/v1",
                _ => string.Empty,
            };
        }

        if (provider.EndpointType == ModelEndpointType.Azure && !trimmed.EndsWith("/openai/v1", StringComparison.OrdinalIgnoreCase))
        {
            return $"{trimmed}/openai/v1";
        }

        return trimmed;
    }
}
