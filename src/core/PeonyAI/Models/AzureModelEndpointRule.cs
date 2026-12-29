// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// Azure 平台端点规则，校验 HTTPS 资源地址、部署名称与 Entra 身份参数，并拼接对应协议的路由后缀。
/// </summary>
internal sealed class AzureModelEndpointRule : IModelEndpointRule
{
    /// <inheritdoc />
    public ModelEndpointType EndpointType => ModelEndpointType.Azure;

    /// <inheritdoc />
    public (ErrorDescriptor Error, string Message)? Validate(ModelProviderConfig config)
    {
        if (config.ApiFormat == ModelApiFormat.GeminiGenerateContent || config.AuthenticationMethod == ModelAuthenticationMethod.None)
        {
            return (PeonyErrors.UnsupportedModelProvider, "Azure does not support this API format and authentication combination.");
        }

        if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out Uri? endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(endpoint.UserInfo)
            || endpoint.AbsolutePath != "/" || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
        {
            return (PeonyErrors.InvalidAzureEndpoint, "Azure OpenAI requires an HTTPS resource endpoint without a path, query or credentials.");
        }

        if (config.AuthenticationMethod == ModelAuthenticationMethod.DefaultAzureCredential)
        {
            if (!IsPublicAzureResource(endpoint))
            {
                return (PeonyErrors.InvalidAzureEndpoint, "Default Azure credentials require an official public Azure resource endpoint on the default HTTPS port.");
            }

            if (config.TenantId is not null || config.ClientId is not null || config.SubscriptionId is not null)
            {
                return (PeonyErrors.UnsupportedModelProvider, "Default Azure credentials do not accept explicit tenant, client or subscription IDs.");
            }
        }

        if (string.IsNullOrWhiteSpace(config.DefaultModel))
        {
            return (PeonyErrors.DeploymentRequired, "Azure OpenAI deployment name is required.");
        }

        if (config.AuthenticationMethod == ModelAuthenticationMethod.ClientSecret
            && (!Guid.TryParse(config.TenantId, out _) || !Guid.TryParse(config.ClientId, out _)))
        {
            return (PeonyErrors.InvalidClientIdentity, "Client Secret authentication requires valid tenant and client IDs.");
        }

        if (config.AuthenticationMethod == ModelAuthenticationMethod.AzureCli && config.TenantId is not null
            && !Guid.TryParse(config.TenantId, out _))
        {
            return (PeonyErrors.InvalidTenantId, "Azure CLI tenant ID must be a GUID when specified.");
        }

        if (config.SubscriptionId is not null
            && (config.AuthenticationMethod != ModelAuthenticationMethod.AzureCli || !Guid.TryParse(config.SubscriptionId, out _)))
        {
            return (PeonyErrors.InvalidSubscriptionId, "A valid subscription ID is only available for Azure CLI authentication.");
        }

        return null;
    }

    /// <inheritdoc />
    public Uri ResolveEndpoint(ModelProviderConfig config)
    {
        string baseUrl = config.BaseUrl ?? throw new InvalidOperationException("Endpoint URL is required.");
        string suffix = config.ApiFormat == ModelApiFormat.AnthropicMessages ? "anthropic/" : "openai/v1/";
        return new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), suffix);
    }

    private static bool IsPublicAzureResource(Uri endpoint) => endpoint.IsDefaultPort && endpoint.HostNameType == UriHostNameType.Dns
        && (endpoint.IdnHost.EndsWith(".openai.azure.com", StringComparison.OrdinalIgnoreCase)
            || endpoint.IdnHost.EndsWith(".cognitiveservices.azure.com", StringComparison.OrdinalIgnoreCase)
            || endpoint.IdnHost.EndsWith(".services.ai.azure.com", StringComparison.OrdinalIgnoreCase));
}
