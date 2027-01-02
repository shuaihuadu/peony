// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 本地 Anthropic 协议桥接器的跨模型提供方路由编码工具：
/// 允许单个 <c>ANTHROPIC_BASE_URL</c> 会话按模型名将不同角色槽位（如辅助模型、子任务模型）转发到不同的 Peony 自定义模型提供方。
/// </summary>
public static class AnthropicBridgeModelRoute
{
    private const string Prefix = "peony-route:";

    /// <summary>
    /// 将目标模型提供方标识与模型名称编码为桥接器可识别的路由模型名。
    /// </summary>
    /// <param name="providerId">目标模型提供方标识。</param>
    /// <param name="modelId">目标模型名称。</param>
    /// <returns>带路由前缀的模型名。</returns>
    public static string Format(string providerId, string modelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        return $"{Prefix}{Uri.EscapeDataString(providerId.Trim())}:{modelId.Trim()}";
    }

    /// <summary>
    /// 尝试解析桥接器路由模型名，提取目标提供方标识与真实模型名称。
    /// </summary>
    /// <param name="requestedModel">请求体中的 <c>model</c> 字段值。</param>
    /// <param name="providerId">解析得到的目标模型提供方标识。</param>
    /// <param name="modelId">解析得到的真实模型名称（保留模型名内可能包含的冒号，如 Ollama 标签）。</param>
    /// <returns>若输入符合路由格式则返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public static bool TryParse(string? requestedModel, out string providerId, out string modelId)
    {
        providerId = string.Empty;
        modelId = string.Empty;
        if (string.IsNullOrWhiteSpace(requestedModel))
        {
            return false;
        }

        string trimmed = requestedModel.Trim();
        if (!trimmed.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        string rest = trimmed[Prefix.Length..];
        int separator = rest.IndexOf(':', StringComparison.Ordinal);
        if (separator <= 0 || separator >= rest.Length - 1)
        {
            return false;
        }

        string decodedProvider = Uri.UnescapeDataString(rest[..separator]).Trim();
        string parsedModel = rest[(separator + 1)..].Trim();
        if (string.IsNullOrWhiteSpace(decodedProvider) || string.IsNullOrWhiteSpace(parsedModel))
        {
            return false;
        }

        providerId = decodedProvider;
        modelId = parsedModel;
        return true;
    }
}
