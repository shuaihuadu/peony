// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 提供内置的模型厂商快捷预设，以及每个平台端点所支持的协议、认证方式与扩展字段定义。
/// </summary>
public static class ModelProviderCatalogProvider
{
    private static readonly ModelProviderFieldDescriptor[] standardApiKeyFields =
    [
        new("apiKey", IsSecret: true, Required: true, [ModelAuthenticationMethod.ApiKey]),
    ];

    private static readonly ModelProviderFieldDescriptor[] azureFields =
    [
        new("apiKey", IsSecret: true, Required: true, [ModelAuthenticationMethod.ApiKey]),
        new(ModelProviderConfig.TenantIdOptionKey, IsSecret: false, Required: false, [ModelAuthenticationMethod.AzureCli]),
        new(ModelProviderConfig.SubscriptionIdOptionKey, IsSecret: false, Required: false, [ModelAuthenticationMethod.AzureCli]),
        new(ModelProviderConfig.TenantIdOptionKey, IsSecret: false, Required: true, [ModelAuthenticationMethod.ClientSecret]),
        new(ModelProviderConfig.ClientIdOptionKey, IsSecret: false, Required: true, [ModelAuthenticationMethod.ClientSecret]),
        new("clientSecret", IsSecret: true, Required: true, [ModelAuthenticationMethod.ClientSecret]),
    ];

    private static readonly ModelProviderCatalog catalog = new(
        Presets:
        [
            new("azure-openai", "Azure OpenAI", ModelEndpointType.Azure, ModelApiFormat.OpenAIResponses, ModelAuthenticationMethod.DefaultAzureCredential, "https://resource.openai.azure.com/", ""),
            new("azure-foundry", "Azure AI Foundry", ModelEndpointType.Azure, ModelApiFormat.OpenAIResponses, ModelAuthenticationMethod.DefaultAzureCredential, "https://resource.services.ai.azure.com/", ""),
            new("azure-ai-project", "Azure AI Project", ModelEndpointType.Azure, ModelApiFormat.OpenAIResponses, ModelAuthenticationMethod.DefaultAzureCredential, "https://resource.services.ai.azure.com/api/projects/my-project", ""),
            new("openai", "OpenAI", ModelEndpointType.OpenAI, ModelApiFormat.OpenAIResponses, ModelAuthenticationMethod.ApiKey, null, ""),
            new("anthropic", "Anthropic", ModelEndpointType.Anthropic, ModelApiFormat.AnthropicMessages, ModelAuthenticationMethod.ApiKey, null, ""),
            new("google", "Google Gemini", ModelEndpointType.Google, ModelApiFormat.GeminiGenerateContent, ModelAuthenticationMethod.ApiKey, null, ""),
            new("deepseek", "DeepSeek", ModelEndpointType.DeepSeek, ModelApiFormat.OpenAIChatCompletions, ModelAuthenticationMethod.ApiKey, null, ""),
            new("ollama", "Ollama", ModelEndpointType.Custom, ModelApiFormat.OpenAIChatCompletions, ModelAuthenticationMethod.None, "http://127.0.0.1:11434/v1", ""),
            new("custom", "Custom Compatible", ModelEndpointType.Custom, ModelApiFormat.OpenAIChatCompletions, ModelAuthenticationMethod.ApiKey, "http://127.0.0.1:11434/v1", ""),
        ],
        Endpoints:
        [
            new(
                ModelEndpointType.Azure,
                [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.OpenAIResponses, ModelApiFormat.AnthropicMessages],
                [ModelAuthenticationMethod.DefaultAzureCredential, ModelAuthenticationMethod.ApiKey, ModelAuthenticationMethod.AzureCli, ModelAuthenticationMethod.ClientSecret],
                ModelAuthenticationMethod.DefaultAzureCredential,
                RequiresEndpointUrl: true,
                "https://resource.services.ai.azure.com",
                azureFields),
            new(
                ModelEndpointType.OpenAI,
                [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.OpenAIResponses],
                [ModelAuthenticationMethod.ApiKey],
                ModelAuthenticationMethod.ApiKey,
                RequiresEndpointUrl: false,
                "https://api.openai.com/v1",
                standardApiKeyFields),
            new(
                ModelEndpointType.Anthropic,
                [ModelApiFormat.AnthropicMessages],
                [ModelAuthenticationMethod.ApiKey],
                ModelAuthenticationMethod.ApiKey,
                RequiresEndpointUrl: false,
                "https://api.anthropic.com",
                standardApiKeyFields),
            new(
                ModelEndpointType.Aws,
                [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.AnthropicMessages],
                [ModelAuthenticationMethod.ApiKey],
                ModelAuthenticationMethod.ApiKey,
                RequiresEndpointUrl: true,
                "https://bedrock-runtime.us-east-1.amazonaws.com",
                standardApiKeyFields),
            new(
                ModelEndpointType.Google,
                [ModelApiFormat.GeminiGenerateContent],
                [ModelAuthenticationMethod.ApiKey],
                ModelAuthenticationMethod.ApiKey,
                RequiresEndpointUrl: false,
                "https://generativelanguage.googleapis.com",
                standardApiKeyFields),
            new(
                ModelEndpointType.DeepSeek,
                [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.AnthropicMessages],
                [ModelAuthenticationMethod.ApiKey],
                ModelAuthenticationMethod.ApiKey,
                RequiresEndpointUrl: false,
                "https://api.deepseek.com/v1",
                standardApiKeyFields),
            new(
                ModelEndpointType.Custom,
                [ModelApiFormat.OpenAIChatCompletions, ModelApiFormat.OpenAIResponses, ModelApiFormat.AnthropicMessages, ModelApiFormat.GeminiGenerateContent],
                [ModelAuthenticationMethod.ApiKey, ModelAuthenticationMethod.None],
                ModelAuthenticationMethod.ApiKey,
                RequiresEndpointUrl: true,
                "http://127.0.0.1:11434/v1",
                standardApiKeyFields),
        ]);

    /// <summary>
    /// 获取当前支持的全部厂商预设与平台端点能力目录。
    /// </summary>
    /// <returns>只读的模型提供方目录对象。</returns>
    public static ModelProviderCatalog GetCatalog() => catalog;
}
