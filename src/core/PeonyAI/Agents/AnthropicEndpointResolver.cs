// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 统一解析面向 Anthropic Messages 协议客户端（Claude Code、GitHub Copilot、Pi Agent 等）的上游直连或本地兼容桥接端点。
/// </summary>
internal static class AnthropicEndpointResolver
{
    private const string LocalBridgeFallbackApiKey = "peony-local-bridge";

    /// <summary>
    /// 根据模型提供方配置解析目标 Anthropic 兼容基地址与鉴权密钥。
    /// </summary>
    /// <param name="provider">主模型提供方配置。</param>
    /// <param name="secretStore">进程内模型密钥存储。</param>
    /// <param name="hostEndpoint">本地宿主监听地址与认证令牌。</param>
    /// <param name="forceLocalBridge">是否强制走本地兼容桥接（例如存在跨提供方的角色模型路由时）。</param>
    /// <returns>目标基地址与可选的鉴权密钥。</returns>
    public static (string BaseUrl, string? ApiKey) Resolve(
        ModelProviderConfig provider,
        IModelSecretStore secretStore,
        HostRuntimeEndpoint hostEndpoint,
        bool forceLocalBridge = false)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(secretStore);
        ArgumentNullException.ThrowIfNull(hostEndpoint);

        if (!forceLocalBridge
            && provider.ApiFormat == ModelApiFormat.AnthropicMessages
            && provider.EndpointType != ModelEndpointType.Azure)
        {
            string baseUrl = ClaudeMessagesChatClientProvider.NormalizeAnthropicBaseUrl(provider.BaseUrl);
            string? apiKey = secretStore.GetSecret(provider.Id);
            return (baseUrl, string.IsNullOrWhiteSpace(apiKey) ? null : apiKey);
        }

        string hostBase = hostEndpoint.BaseUrl.Trim().TrimEnd('/');
        string bridgeUrl = $"{hostBase}/compat/anthropic/{Uri.EscapeDataString(provider.Id)}";
        string bridgeApiKey = !string.IsNullOrWhiteSpace(hostEndpoint.HostToken)
            ? hostEndpoint.HostToken
            : LocalBridgeFallbackApiKey;
        return (bridgeUrl, bridgeApiKey);
    }
}
