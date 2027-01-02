// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// Azure 平台端点规则，统一兼容 Azure OpenAI、Azure AI Foundry 资源根地址与 Azure AI Project 项目地址（<c>/api/projects/{project}</c>）。
/// </summary>
internal sealed class AzureModelEndpointRule : IModelEndpointRule
{
    private const string ProjectsPrefix = "/api/projects/";

    private static readonly ModelProviderFieldDescriptor[] azureFields =
    [
        new("apiKey", IsSecret: true, Required: true, [ModelAuthenticationMethod.ApiKey]),
        new(ModelProviderConfig.TenantIdOptionKey, IsSecret: false, Required: false, [ModelAuthenticationMethod.AzureCli]),
        new(ModelProviderConfig.SubscriptionIdOptionKey, IsSecret: false, Required: false, [ModelAuthenticationMethod.AzureCli]),
        new(ModelProviderConfig.TenantIdOptionKey, IsSecret: false, Required: true, [ModelAuthenticationMethod.ClientSecret]),
        new(ModelProviderConfig.ClientIdOptionKey, IsSecret: false, Required: true, [ModelAuthenticationMethod.ClientSecret]),
        new("clientSecret", IsSecret: true, Required: true, [ModelAuthenticationMethod.ClientSecret]),
    ];

    /// <inheritdoc />
    public ModelEndpointType EndpointType => ModelEndpointType.Azure;

    /// <inheritdoc />
    public ModelProviderEndpointDescriptor Descriptor { get; } = new(
        ModelEndpointType.Azure,
        [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.OpenAIResponses, ModelApiFormat.AnthropicMessages],
        [ModelAuthenticationMethod.DefaultAzureCredential, ModelAuthenticationMethod.ApiKey, ModelAuthenticationMethod.AzureCli, ModelAuthenticationMethod.ClientSecret],
        ModelAuthenticationMethod.DefaultAzureCredential,
        RequiresEndpointUrl: true,
        "https://resource.services.ai.azure.com",
        azureFields);

    /// <inheritdoc />
    public (ErrorDescriptor Error, string Message)? Validate(ModelProviderConfig config)
    {
        if (config.ApiFormat == ModelApiFormat.GeminiGenerateContent || config.AuthenticationMethod == ModelAuthenticationMethod.None)
        {
            return (PeonyErrors.UnsupportedModelProvider, "Azure does not support this API format and authentication combination.");
        }

        if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out Uri? endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(endpoint.UserInfo)
            || !IsSupportedAzurePath(endpoint.AbsolutePath)
            || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
        {
            return (PeonyErrors.InvalidAzureEndpoint, "Azure requires an HTTPS resource endpoint or an Azure AI Project endpoint (/api/projects/<project>) without query or credentials.");
        }

        return ValidateAzureIdentity(config, endpoint);
    }

    internal static (ErrorDescriptor Error, string Message)? ValidateAzureIdentity(ModelProviderConfig config, Uri endpoint)
    {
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
        Uri parsed = new(baseUrl);
        Uri resourceRoot = new(parsed.GetLeftPart(UriPartial.Authority) + "/");
        string suffix = config.ApiFormat == ModelApiFormat.AnthropicMessages ? "anthropic/" : "openai/v1/";
        return new Uri(resourceRoot, suffix);
    }

    private static bool IsSupportedAzurePath(string absolutePath)
    {
        if (absolutePath == "/")
        {
            return true;
        }

        string trimmed = absolutePath.TrimEnd('/');
        if (!trimmed.StartsWith(ProjectsPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string projectName = trimmed[ProjectsPrefix.Length..];
        return !string.IsNullOrWhiteSpace(projectName) && !projectName.Contains('/', StringComparison.Ordinal);
    }

    private static bool IsPublicAzureResource(Uri endpoint) => endpoint.IsDefaultPort && endpoint.HostNameType == UriHostNameType.Dns
        && (endpoint.IdnHost.EndsWith(".openai.azure.com", StringComparison.OrdinalIgnoreCase)
            || endpoint.IdnHost.EndsWith(".cognitiveservices.azure.com", StringComparison.OrdinalIgnoreCase)
            || endpoint.IdnHost.EndsWith(".services.ai.azure.com", StringComparison.OrdinalIgnoreCase));
}
