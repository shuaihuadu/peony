// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// Claude Code 运行时的环境变量解析策略：支持 Anthropic 直连与 OpenAI/Azure 本地协议桥接，
/// 并将全部内部角色槽位默认同步到主模型或用户指定的自定义模型。
/// </summary>
/// <param name="secretStore">进程内模型密钥存储。</param>
/// <param name="hostEndpoint">本地宿主监听地址与认证令牌。</param>
/// <param name="providerRepository">可选的模型提供方仓储，用于解析跨提供方的角色模型映射。</param>
public sealed class ClaudeCodeEnvironmentStrategy(
    IModelSecretStore secretStore,
    HostRuntimeEndpoint hostEndpoint,
    IModelProviderRepository? providerRepository = null) : IAgentEnvironmentStrategy
{
    private const string LocalBridgeFallbackApiKey = "peony-local-bridge";

    /// <inheritdoc />
    public bool CanHandle(string agentId)
    {
        return string.Equals(agentId, "claude-code", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string>? BuildEnvironment(ModelProviderConfig provider, AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);
        return this.BuildEnvironmentCore(provider, request, null);
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyDictionary<string, string>?> BuildEnvironmentAsync(
        ModelProviderConfig provider,
        AgentRunRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyList<ModelProviderConfig>? allProviders = null;
        if (providerRepository is not null && request.RoleModels is { Count: > 0 })
        {
            allProviders = await providerRepository.ListModelProvidersAsync(cancellationToken).ConfigureAwait(false);
        }

        return this.BuildEnvironmentCore(provider, request, allProviders);
    }

    private Dictionary<string, string>? BuildEnvironmentCore(
        ModelProviderConfig provider,
        AgentRunRequest request,
        IReadOnlyList<ModelProviderConfig>? allProviders)
    {
        string effectiveModel = !string.IsNullOrWhiteSpace(request.ModelId)
            ? request.ModelId.Trim()
            : provider.DefaultModel.Trim();

        (string? auxiliaryValue, bool auxiliaryCrossProvider) = ResolveRoleSlot(
            provider,
            request.RoleModels,
            AgentModelRoles.Auxiliary,
            allProviders);
        (string? subagentValue, bool subagentCrossProvider) = ResolveRoleSlot(
            provider,
            request.RoleModels,
            AgentModelRoles.Subagent,
            allProviders);

        bool requiresLocalBridge = auxiliaryCrossProvider || subagentCrossProvider;

        Dictionary<string, string> resolved = new(StringComparer.Ordinal)
        {
            // 显式关闭云端直连开关，避免被用户本机 ~/.claude/settings.json 里的 Foundry/Bedrock/Vertex 配置劫持路由。
            ["CLAUDE_CODE_USE_FOUNDRY"] = "0",
            ["CLAUDE_CODE_USE_BEDROCK"] = "0",
            ["CLAUDE_CODE_USE_VERTEX"] = "0",
            ["ANTHROPIC_FOUNDRY_RESOURCE"] = string.Empty,
        };

        switch (provider.ApiFormat)
        {
            case ModelApiFormat.AnthropicMessages when provider.EndpointType != ModelEndpointType.Azure && !requiresLocalBridge:
            {
                resolved["ANTHROPIC_BASE_URL"] = ClaudeMessagesChatClientProvider.NormalizeAnthropicBaseUrl(provider.BaseUrl);
                string? apiKey = secretStore.GetSecret(provider.Id);
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    resolved["ANTHROPIC_API_KEY"] = apiKey;
                }

                break;
            }

            case ModelApiFormat.OpenAIChatCompletions:
            case ModelApiFormat.OpenAIResponses:
            case ModelApiFormat.AnthropicMessages:
            case ModelApiFormat.GeminiGenerateContent:
            {
                string hostBase = hostEndpoint.BaseUrl.Trim().TrimEnd('/');
                resolved["ANTHROPIC_BASE_URL"] = $"{hostBase}/compat/anthropic/{Uri.EscapeDataString(provider.Id)}";
                resolved["ANTHROPIC_API_KEY"] = !string.IsNullOrWhiteSpace(hostEndpoint.HostToken)
                    ? hostEndpoint.HostToken
                    : LocalBridgeFallbackApiKey;
                break;
            }

            default:
                return null;
        }

        if (!string.IsNullOrWhiteSpace(effectiveModel))
        {
            resolved["ANTHROPIC_MODEL"] = effectiveModel;
            resolved["ANTHROPIC_DEFAULT_OPUS_MODEL"] = effectiveModel;
            resolved["ANTHROPIC_DEFAULT_SONNET_MODEL"] = effectiveModel;
            resolved["ANTHROPIC_SMALL_FAST_MODEL"] = auxiliaryValue ?? effectiveModel;
            resolved["ANTHROPIC_DEFAULT_HAIKU_MODEL"] = auxiliaryValue ?? effectiveModel;
            resolved["CLAUDE_CODE_SUBAGENT_MODEL"] = subagentValue ?? effectiveModel;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(auxiliaryValue))
            {
                resolved["ANTHROPIC_SMALL_FAST_MODEL"] = auxiliaryValue;
                resolved["ANTHROPIC_DEFAULT_HAIKU_MODEL"] = auxiliaryValue;
            }

            if (!string.IsNullOrWhiteSpace(subagentValue))
            {
                resolved["CLAUDE_CODE_SUBAGENT_MODEL"] = subagentValue;
            }
        }

        return resolved;
    }

    private static (string? ModelValue, bool CrossProvider) ResolveRoleSlot(
        ModelProviderConfig primaryProvider,
        IReadOnlyDictionary<string, AgentModelTarget>? roleModels,
        string roleKey,
        IReadOnlyList<ModelProviderConfig>? allProviders)
    {
        if (roleModels is null || roleModels.Count == 0)
        {
            return (null, false);
        }

        AgentModelTarget? target = null;
        foreach (KeyValuePair<string, AgentModelTarget> pair in roleModels)
        {
            if (string.Equals(pair.Key, roleKey, StringComparison.OrdinalIgnoreCase))
            {
                target = pair.Value;
                break;
            }
        }

        if (target is null || string.IsNullOrWhiteSpace(target.ProviderId))
        {
            return (null, false);
        }

        string targetProviderId = target.ProviderId.Trim();
        bool sameProvider = string.Equals(targetProviderId, primaryProvider.Id, StringComparison.OrdinalIgnoreCase);
        if (sameProvider)
        {
            string sameModel = !string.IsNullOrWhiteSpace(target.ModelId)
                ? target.ModelId.Trim()
                : primaryProvider.DefaultModel.Trim();
            return string.IsNullOrWhiteSpace(sameModel) ? (null, false) : (sameModel, false);
        }

        ModelProviderConfig? resolvedProvider = allProviders?.FirstOrDefault(p =>
            p.Enabled && string.Equals(p.Id, targetProviderId, StringComparison.OrdinalIgnoreCase));
        if (resolvedProvider is null)
        {
            // 若在同步路径或未查到目标提供方，安全退回主模型避免发往无效路由。
            return (null, false);
        }

        string routedModel = !string.IsNullOrWhiteSpace(target.ModelId)
            ? target.ModelId.Trim()
            : resolvedProvider.DefaultModel.Trim();
        if (string.IsNullOrWhiteSpace(routedModel))
        {
            return (null, false);
        }

        return (AnthropicBridgeModelRoute.Format(resolvedProvider.Id, routedModel), true);
    }
}
