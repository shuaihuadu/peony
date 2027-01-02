// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 管理系统内置工具的注册与开关状态，并通过 <see cref="IAppSettingsStore"/> 持久化禁用列表。
/// </summary>
/// <param name="providers">已注册的系统内置工具提供器集合。</param>
/// <param name="settingsStore">可选的应用设置存储，用于跨重启持久化工具开关状态。</param>
public sealed class BuiltInToolRegistry(
    IEnumerable<IBuiltInToolProvider> providers,
    IAppSettingsStore? settingsStore = null)
{
    private const string DisabledToolsSettingsKey = "disabled_builtin_tools";
    private readonly Lock _persistGate = new();
    private volatile bool _loadedFromStore;

    private readonly Dictionary<string, IBuiltInToolProvider> _providers = providers
        .GroupBy(static p => p.Descriptor.Id, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(static g => g.Key, static g => g.Last(), StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, BuiltInToolDescriptor> _tools = new(
        providers.Select(static p => new KeyValuePair<string, BuiltInToolDescriptor>(p.Descriptor.Id, p.Descriptor)),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 从本地设置存储加载已持久化的内置工具禁用列表（幂等）。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (this._loadedFromStore || settingsStore is null)
        {
            this._loadedFromStore = true;
            return;
        }

        string? raw = await settingsStore.GetSettingAsync(DisabledToolsSettingsKey, cancellationToken).ConfigureAwait(false);
        this.ApplyPersistedDisabledList(raw);
        this._loadedFromStore = true;
    }

    /// <summary>
    /// 列出所有已注册的系统内置工具。
    /// </summary>
    /// <returns>按名称排序的内置工具描述集合。</returns>
    public IReadOnlyList<BuiltInToolDescriptor> ListTools()
    {
        this.EnsureLoadedSync();
        return [.. this._tools.Values.OrderBy(static tool => tool.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// 异步列出所有已注册的系统内置工具（首次调用时从持久化存储同步开关状态）。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按名称排序的内置工具描述集合。</returns>
    public async Task<IReadOnlyList<BuiltInToolDescriptor>> ListToolsAsync(CancellationToken cancellationToken = default)
    {
        await this.EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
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
        this.EnsureLoadedSync();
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
    /// 更新指定系统内置工具的启用状态（同步兼容版本）。
    /// </summary>
    /// <param name="toolId">工具唯一标识。</param>
    /// <param name="enabled">目标启用状态。</param>
    /// <returns>更新后的工具描述；未找到时返回 <see langword="null"/>。</returns>
    public BuiltInToolDescriptor? SetEnabled(string toolId, bool enabled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toolId);
        this.EnsureLoadedSync();
        BuiltInToolDescriptor? updated = this.UpdateInMemory(toolId, enabled);
        if (updated is not null && settingsStore is not null)
        {
            string json = this.SerializeDisabledIds();
            settingsStore.SetSettingAsync(DisabledToolsSettingsKey, json, CancellationToken.None).GetAwaiter().GetResult();
        }

        return updated;
    }

    /// <summary>
    /// 异步更新指定系统内置工具的启用状态并持久化到本地设置存储。
    /// </summary>
    /// <param name="toolId">工具唯一标识。</param>
    /// <param name="enabled">目标启用状态。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>更新后的工具描述；未找到时返回 <see langword="null"/>。</returns>
    public async Task<BuiltInToolDescriptor?> SetEnabledAsync(string toolId, bool enabled, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toolId);
        await this.EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
        BuiltInToolDescriptor? updated = this.UpdateInMemory(toolId, enabled);
        if (updated is not null && settingsStore is not null)
        {
            string json = this.SerializeDisabledIds();
            await settingsStore.SetSettingAsync(DisabledToolsSettingsKey, json, cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }

    private BuiltInToolDescriptor? UpdateInMemory(string toolId, bool enabled)
    {
        lock (this._persistGate)
        {
            if (!this._tools.TryGetValue(toolId, out BuiltInToolDescriptor? existing))
            {
                return null;
            }

            BuiltInToolDescriptor updated = existing with { Enabled = enabled };
            this._tools[toolId] = updated;
            return updated;
        }
    }

    private void EnsureLoadedSync()
    {
        if (this._loadedFromStore || settingsStore is null)
        {
            this._loadedFromStore = true;
            return;
        }

        try
        {
            string? raw = settingsStore.GetSettingAsync(DisabledToolsSettingsKey, CancellationToken.None).GetAwaiter().GetResult();
            this.ApplyPersistedDisabledList(raw);
        }
        catch (Exception)
        {
            // Keep default enabled states if settings store is not initialized yet.
        }
        finally
        {
            this._loadedFromStore = true;
        }
    }

    private void ApplyPersistedDisabledList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        try
        {
            string[]? disabledIds = JsonSerializer.Deserialize<string[]>(raw, JsonDefaults.Web);
            if (disabledIds is null || disabledIds.Length == 0)
            {
                return;
            }

            HashSet<string> disabledSet = new(disabledIds, StringComparer.OrdinalIgnoreCase);
            lock (this._persistGate)
            {
                foreach (string id in this._tools.Keys.ToArray())
                {
                    if (disabledSet.Contains(id) && this._tools.TryGetValue(id, out BuiltInToolDescriptor? current))
                    {
                        this._tools[id] = current with { Enabled = false };
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Ignore malformed persisted settings.
        }
    }

    private string SerializeDisabledIds()
    {
        lock (this._persistGate)
        {
            string[] disabled = [.. this._tools.Values
                .Where(static t => !t.Enabled)
                .Select(static t => t.Id)
                .Order(StringComparer.OrdinalIgnoreCase)];
            return JsonSerializer.Serialize(disabled, JsonDefaults.Web);
        }
    }
}
