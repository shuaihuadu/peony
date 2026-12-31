// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 通用标准端点规则，用于 OpenAI、Anthropic、Google 以及自定义兼容接口的能力描述、配置校验与地址解析。
/// </summary>
/// <param name="endpointType">对应的端点类型。</param>
/// <param name="defaultUrl">用户未填写地址时使用的默认官方地址；自定义端点为 <see langword="null"/>。</param>
/// <param name="endpointPlaceholder">前端展示的示例地址占位符。</param>
/// <param name="supportedFormats">该平台允许使用的接口协议列表；为空表示允许所有协议。</param>
/// <param name="allowNoAuthentication">是否允许使用「无认证」方式（例如本地 Ollama）。</param>
internal sealed class StandardModelEndpointRule(
    ModelEndpointType endpointType,
    string? defaultUrl,
    string endpointPlaceholder,
    ModelApiFormat[] supportedFormats,
    bool allowNoAuthentication) : IModelEndpointRule
{
    private static readonly ModelProviderFieldDescriptor[] standardApiKeyFields =
    [
        new("apiKey", IsSecret: true, Required: true, [ModelAuthenticationMethod.ApiKey]),
    ];

    private static readonly ModelApiFormat[] allFormats =
    [
        ModelApiFormat.OpenAIChatCompletions,
        ModelApiFormat.OpenAIResponses,
        ModelApiFormat.AnthropicMessages,
        ModelApiFormat.GeminiGenerateContent,
    ];

    /// <inheritdoc />
    public ModelEndpointType EndpointType => endpointType;

    /// <inheritdoc />
    public ModelProviderEndpointDescriptor Descriptor { get; } = new(
        endpointType,
        supportedFormats.Length > 0 ? supportedFormats : allFormats,
        allowNoAuthentication
            ? [ModelAuthenticationMethod.ApiKey, ModelAuthenticationMethod.None]
            : [ModelAuthenticationMethod.ApiKey],
        ModelAuthenticationMethod.ApiKey,
        RequiresEndpointUrl: defaultUrl is null,
        endpointPlaceholder,
        standardApiKeyFields);

    /// <inheritdoc />
    public (ErrorDescriptor Error, string Message)? Validate(ModelProviderConfig config)
    {
        if (supportedFormats.Length > 0 && !supportedFormats.Contains(config.ApiFormat))
        {
            return (PeonyErrors.UnsupportedModelProvider, "The API format is not supported by the selected endpoint type.");
        }

        if (config.AuthenticationMethod is not (ModelAuthenticationMethod.ApiKey or ModelAuthenticationMethod.None)
            || config.TenantId is not null || config.ClientId is not null || config.SubscriptionId is not null)
        {
            return (PeonyErrors.UnsupportedEntraAuthentication, "Entra authentication is only available for Azure endpoints.");
        }

        if (config.AuthenticationMethod == ModelAuthenticationMethod.None
            && (!allowNoAuthentication || config.ApiFormat == ModelApiFormat.GeminiGenerateContent))
        {
            return (PeonyErrors.UnsupportedModelProvider, "None authentication is supported only by custom OpenAI or Anthropic endpoints.");
        }

        if (defaultUrl is null && string.IsNullOrWhiteSpace(config.BaseUrl))
        {
            return (PeonyErrors.UnsupportedModelProvider, "Custom endpoint URL is required.");
        }

        if (config.BaseUrl is not null && (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out Uri? customEndpoint)
            || customEndpoint.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(customEndpoint.UserInfo)
            || !string.IsNullOrEmpty(customEndpoint.Query) || !string.IsNullOrEmpty(customEndpoint.Fragment)))
        {
            return (PeonyErrors.UnsupportedModelProvider, "Endpoint must be an HTTP(S) URL without credentials, query or fragment.");
        }

        return null;
    }

    /// <inheritdoc />
    public Uri ResolveEndpoint(ModelProviderConfig config)
    {
        string baseUrl = config.BaseUrl ?? defaultUrl ?? throw new InvalidOperationException("Endpoint URL is required.");
        return new Uri(config.ApiFormat == ModelApiFormat.AnthropicMessages
            ? ClaudeMessagesChatClientProvider.NormalizeAnthropicBaseUrl(baseUrl) + "/"
            : baseUrl.TrimEnd('/') + "/");
    }
}
