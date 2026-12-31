// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 提供内置的模型厂商快捷预设，并直接从 <see cref="IModelEndpointRule"/> 单一事实源聚合各平台端点能力目录。
/// </summary>
public static class ModelProviderCatalogProvider
{
    private static readonly ModelProviderPreset[] defaultPresets =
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
    ];

    private static readonly ModelProviderCatalog catalog = BuildCatalog(ModelEndpointRuleRegistry.DefaultRules);

    /// <summary>
    /// 获取当前支持的全部厂商预设与平台端点能力目录。
    /// </summary>
    /// <returns>只读的模型提供方目录对象。</returns>
    public static ModelProviderCatalog GetCatalog() => catalog;

    /// <summary>
    /// 基于显式注册的端点规则集合构建模型提供方目录。
    /// </summary>
    /// <param name="endpointRules">已注册的端点规则集合。</param>
    /// <returns>聚合后的模型提供方目录对象。</returns>
    public static ModelProviderCatalog BuildCatalog(IEnumerable<IModelEndpointRule> endpointRules)
    {
        ArgumentNullException.ThrowIfNull(endpointRules);
        ModelProviderEndpointDescriptor[] descriptors = [.. endpointRules.Select(static rule => rule.Descriptor)];
        return new ModelProviderCatalog(defaultPresets, descriptors);
    }
}
