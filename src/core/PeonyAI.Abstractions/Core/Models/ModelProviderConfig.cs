// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示已配置的模型提供方非敏感元数据（API Key 等密钥保存在系统安全存储中，不放在本记录里）。
/// </summary>
/// <param name="Id">获取模型提供方唯一编号。</param>
/// <param name="Name">获取展示名称。</param>
/// <param name="ApiFormat">获取通信协议格式。</param>
/// <param name="BaseUrl">获取服务端点地址；官方默认端点可为空。</param>
/// <param name="DefaultModel">获取默认模型名称或云端部署名称。</param>
/// <param name="Enabled">获取是否启用该提供方。</param>
/// <param name="UpdatedAt">获取最后更新时间。</param>
public sealed record ModelProviderConfig(
    string Id,
    string Name,
    ModelApiFormat ApiFormat,
    string? BaseUrl,
    string DefaultModel,
    bool Enabled,
    DateTimeOffset UpdatedAt)
{
    /// <summary>
    /// Entra ID 租户编号在 <see cref="Options"/> 中的键名。
    /// </summary>
    public const string TenantIdOptionKey = "tenantId";

    /// <summary>
    /// Azure CLI 订阅编号在 <see cref="Options"/> 中的键名。
    /// </summary>
    public const string SubscriptionIdOptionKey = "subscriptionId";

    /// <summary>
    /// Entra ID 应用编号在 <see cref="Options"/> 中的键名。
    /// </summary>
    public const string ClientIdOptionKey = "clientId";

    private Dictionary<string, string>? _options;

    /// <summary>
    /// 获取平台端点规则类型。
    /// </summary>
    public ModelEndpointType EndpointType { get; init; }

    /// <summary>
    /// 获取身份认证方式。
    /// </summary>
    public ModelAuthenticationMethod AuthenticationMethod { get; init; }

    /// <summary>
    /// 获取平台或认证方式专属的非敏感扩展参数包（例如租户编号、区域、项目名等，不含任何密钥）。
    /// </summary>
    public IReadOnlyDictionary<string, string>? Options
    {
        get => this._options;
        init => this._options = NormalizeOptions(value);
    }

    /// <summary>
    /// 获取或设置 Entra ID 租户编号；实际保存在 <see cref="Options"/> 的 <c>tenantId</c> 键中。
    /// </summary>
    public string? TenantId
    {
        get => this.GetOption(TenantIdOptionKey);
        init => this._options = WithOption(this._options, TenantIdOptionKey, value);
    }

    /// <summary>
    /// 获取或设置 Azure CLI 订阅编号；实际保存在 <see cref="Options"/> 的 <c>subscriptionId</c> 键中。
    /// </summary>
    public string? SubscriptionId
    {
        get => this.GetOption(SubscriptionIdOptionKey);
        init => this._options = WithOption(this._options, SubscriptionIdOptionKey, value);
    }

    /// <summary>
    /// 获取或设置 Entra ID 应用编号；实际保存在 <see cref="Options"/> 的 <c>clientId</c> 键中。
    /// </summary>
    public string? ClientId
    {
        get => this.GetOption(ClientIdOptionKey);
        init => this._options = WithOption(this._options, ClientIdOptionKey, value);
    }

    /// <summary>
    /// 获取按协议格式与常见模型名称自动推导的支持推理深度列表；返回空列表表示该模型不支持推理深度调节。
    /// </summary>
    public IReadOnlyList<AgentReasoningEffort> SupportedReasoningEfforts =>
        InferSupportedReasoningEfforts(this.ApiFormat, this.EndpointType, this.DefaultModel);

    /// <summary>
    /// 读取指定键的非敏感扩展参数。
    /// </summary>
    /// <param name="key">参数键名（不区分大小写）。</param>
    /// <returns>对应的非空参数值；未配置时返回 <see langword="null"/>。</returns>
    public string? GetOption(string key) =>
        this._options is not null && this._options.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;

    private static IReadOnlyList<AgentReasoningEffort> InferSupportedReasoningEfforts(
        ModelApiFormat apiFormat,
        ModelEndpointType endpointType,
        string? defaultModel)
    {
        string model = (defaultModel ?? string.Empty).Trim().ToLowerInvariant();
        if (apiFormat == ModelApiFormat.AnthropicMessages
            || endpointType == ModelEndpointType.Anthropic
            || model.Contains("claude", StringComparison.Ordinal))
        {
            return [AgentReasoningEffort.Low, AgentReasoningEffort.Medium, AgentReasoningEffort.High, AgentReasoningEffort.ExtraHigh];
        }

        if (apiFormat == ModelApiFormat.GeminiGenerateContent
            || endpointType == ModelEndpointType.Google
            || model.Contains("gemini", StringComparison.Ordinal))
        {
            return [AgentReasoningEffort.None, AgentReasoningEffort.Low, AgentReasoningEffort.Medium, AgentReasoningEffort.High];
        }

        if (IsKnownNonReasoningModel(model))
        {
            return [];
        }

        return [AgentReasoningEffort.None, AgentReasoningEffort.Low, AgentReasoningEffort.Medium, AgentReasoningEffort.High, AgentReasoningEffort.ExtraHigh];
    }

    private static bool IsKnownNonReasoningModel(string normalizedModel) =>
        normalizedModel.StartsWith("gpt-4o", StringComparison.Ordinal)
        || normalizedModel.StartsWith("gpt-4.1", StringComparison.Ordinal)
        || normalizedModel.StartsWith("gpt-4-turbo", StringComparison.Ordinal)
        || normalizedModel.StartsWith("gpt-3.5", StringComparison.Ordinal)
        || string.Equals(normalizedModel, "deepseek-chat", StringComparison.Ordinal);

    /// <inheritdoc />
    public bool Equals(ModelProviderConfig? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        return string.Equals(this.Id, other.Id, StringComparison.Ordinal)
            && string.Equals(this.Name, other.Name, StringComparison.Ordinal)
            && this.ApiFormat == other.ApiFormat
            && string.Equals(this.BaseUrl, other.BaseUrl, StringComparison.Ordinal)
            && string.Equals(this.DefaultModel, other.DefaultModel, StringComparison.Ordinal)
            && this.Enabled == other.Enabled
            && this.UpdatedAt == other.UpdatedAt
            && this.EndpointType == other.EndpointType
            && this.AuthenticationMethod == other.AuthenticationMethod
            && OptionsEqual(this._options, other._options);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(this.Id);
        hash.Add(this.Name);
        hash.Add(this.ApiFormat);
        hash.Add(this.BaseUrl);
        hash.Add(this.DefaultModel);
        hash.Add(this.Enabled);
        hash.Add(this.UpdatedAt);
        hash.Add(this.EndpointType);
        hash.Add(this.AuthenticationMethod);
        if (this._options is not null)
        {
            foreach (KeyValuePair<string, string> pair in this._options.OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase))
            {
                hash.Add(pair.Key, StringComparer.OrdinalIgnoreCase);
                hash.Add(pair.Value, StringComparer.Ordinal);
            }
        }

        return hash.ToHashCode();
    }

    private static Dictionary<string, string>? NormalizeOptions(IReadOnlyDictionary<string, string>? options)
    {
        if (options is null || options.Count == 0)
        {
            return null;
        }

        Dictionary<string, string> normalized = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in options)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
            {
                continue;
            }

            normalized[pair.Key.Trim()] = pair.Value.Trim();
        }

        return normalized.Count == 0 ? null : normalized;
    }

    private static Dictionary<string, string>? WithOption(Dictionary<string, string>? current, string key, string? value)
    {
        Dictionary<string, string> updated = current is null
            ? new(StringComparer.OrdinalIgnoreCase)
            : new(current, StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(value))
        {
            updated.Remove(key);
        }
        else
        {
            updated[key] = value.Trim();
        }

        return updated.Count == 0 ? null : updated;
    }

    private static bool OptionsEqual(Dictionary<string, string>? left, Dictionary<string, string>? right)
    {
        int leftCount = left?.Count ?? 0;
        int rightCount = right?.Count ?? 0;
        if (leftCount != rightCount)
        {
            return false;
        }

        if (leftCount == 0)
        {
            return true;
        }

        foreach (KeyValuePair<string, string> pair in left!)
        {
            if (!right!.TryGetValue(pair.Key, out string? otherValue) || !string.Equals(pair.Value, otherValue, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
