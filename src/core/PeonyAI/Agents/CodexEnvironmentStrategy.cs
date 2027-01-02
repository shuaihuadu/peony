// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// Codex 运行时的环境变量解析策略：当用户显式选用 Peony AI 模型时，将对应的 OpenAI / 兼容端点与凭据注入 <c>codex app-server</c>。
/// </summary>
/// <param name="secretStore">进程内模型密钥存储。</param>
/// <param name="connectionResolver">可选的连接与令牌解析器（用于 Azure 默认凭据 / Azure CLI / 客户端密钥动态获取短期访问令牌）。</param>
public sealed class CodexEnvironmentStrategy(
    IModelSecretStore secretStore,
    ModelConnectionResolver? connectionResolver = null) : IAgentEnvironmentStrategy
{
    /// <inheritdoc />
    public bool CanHandle(string agentId) =>
        string.Equals(agentId, "codex", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string>? BuildEnvironment(ModelProviderConfig provider, AgentRunRequest request)
    {
        return this.BuildEnvironmentCore(provider, request, secretStore.GetSecret(provider.Id));
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyDictionary<string, string>?> BuildEnvironmentAsync(
        ModelProviderConfig provider,
        AgentRunRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);

        string? credential = secretStore.GetSecret(provider.Id);
        if (string.IsNullOrWhiteSpace(credential)
            && connectionResolver is not null
            && provider.AuthenticationMethod is ModelAuthenticationMethod.DefaultAzureCredential
                or ModelAuthenticationMethod.AzureCli
                or ModelAuthenticationMethod.ClientSecret)
        {
            ModelConnectionContext connection = connectionResolver.Resolve(provider);
            using HttpRequestMessage probe = new(HttpMethod.Post, connection.Endpoint);
            await connection.Authentication.AuthenticateAsync(probe, cancellationToken).ConfigureAwait(false);
            credential = probe.Headers.Authorization?.Parameter;
        }

        return this.BuildEnvironmentCore(provider, request, credential);
    }

    private Dictionary<string, string>? BuildEnvironmentCore(
        ModelProviderConfig provider,
        AgentRunRequest request,
        string? credential)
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

        if (!string.IsNullOrWhiteSpace(credential))
        {
            resolved["PEONYAI_CODEX_API_KEY"] = credential;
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
