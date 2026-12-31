// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 汇总所有通过 DI 自注册的消息通道插件（<see cref="IChannelProvider"/>），对外提供目录元数据与按类型查表分发。
/// </summary>
/// <param name="providers">已注册的消息通道插件集合。</param>
public sealed class ChannelRegistry(IEnumerable<IChannelProvider> providers)
{
    private readonly Dictionary<string, IChannelProvider> _providers = providers
        .GroupBy(static p => p.Descriptor.ProviderType, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(static g => g.Key, static g => g.Last(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 列出全部已注册消息通道提供方的元数据目录（供桌面端动态渲染配置表单）。
    /// </summary>
    /// <returns>按名称排序的通道提供方元数据列表。</returns>
    public IReadOnlyList<ChannelProviderDescriptor> ListCatalog() =>
        [.. this._providers.Values
            .Select(static p => p.Descriptor)
            .OrderBy(static d => d.DisplayName, StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// 按提供方类型查找对应的消息通道插件。
    /// </summary>
    /// <param name="providerType">提供方类型标识（如 <c>slack</c>）。</param>
    /// <returns>匹配的插件；不存在时返回 <see langword="null"/>。</returns>
    public IChannelProvider? FindProvider(string providerType)
    {
        if (string.IsNullOrWhiteSpace(providerType))
        {
            return null;
        }

        return this._providers.TryGetValue(providerType.Trim(), out IChannelProvider? provider)
            ? provider
            : null;
    }
}
