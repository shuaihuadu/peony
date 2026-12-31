// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 管理系统内置工具的注册与开关状态，供后续迭代逐步扩展具体内置工具。
/// </summary>
/// <param name="providers">已注册的系统内置工具提供器集合。</param>
public sealed class BuiltInToolRegistry(IEnumerable<IBuiltInToolProvider> providers)
{
    private readonly Dictionary<string, IBuiltInToolProvider> _providers = providers
        .GroupBy(static p => p.Descriptor.Id, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(static g => g.Key, static g => g.Last(), StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, BuiltInToolDescriptor> _tools = new(
        providers.Select(static p => new KeyValuePair<string, BuiltInToolDescriptor>(p.Descriptor.Id, p.Descriptor)),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 列出所有已注册的系统内置工具。
    /// </summary>
    /// <returns>按名称排序的内置工具描述集合。</returns>
    public IReadOnlyList<BuiltInToolDescriptor> ListTools()
    {
        return [.. this._tools.Values.OrderBy(static tool => tool.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// 为当前任务上下文构造所有处于启用状态的系统内置工具。
    /// </summary>
    /// <param name="context">单轮任务执行上下文。</param>
    /// <returns>已启用的工具集合。</returns>
    public IReadOnlyList<AITool> CreateEnabledTools(BuiltInToolExecutionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        List<AITool> enabledTools = [];
        foreach (BuiltInToolDescriptor descriptor in this._tools.Values)
        {
            if (!descriptor.Enabled)
            {
                continue;
            }

            if (this._providers.TryGetValue(descriptor.Id, out IBuiltInToolProvider? provider)
                && provider.CreateTool(context) is AITool tool)
            {
                enabledTools.Add(tool);
            }
        }

        return enabledTools;
    }

    /// <summary>
    /// 更新指定系统内置工具的启用状态。
    /// </summary>
    /// <param name="toolId">工具唯一标识。</param>
    /// <param name="enabled">目标启用状态。</param>
    /// <returns>更新后的工具描述；未找到时返回 <see langword="null"/>。</returns>
    public BuiltInToolDescriptor? SetEnabled(string toolId, bool enabled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toolId);
        if (!this._tools.TryGetValue(toolId, out BuiltInToolDescriptor? existing))
        {
            return null;
        }

        BuiltInToolDescriptor updated = existing with { Enabled = enabled };
        this._tools[toolId] = updated;
        return updated;
    }
}
