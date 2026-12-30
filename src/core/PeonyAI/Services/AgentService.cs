// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Logging;

namespace PeonyAI;

/// <summary>
/// 管理本机可用的智能体目录，以及用户自定义的专属智能体。
/// </summary>
/// <param name="store">保存用户自定义智能体配置的存储。</param>
/// <param name="registry">提供内置和外部智能体运行状态的注册表。</param>
/// <param name="installer">检查和安装外部智能体命令行的工具。</param>
/// <param name="logger">可选的日志记录器。</param>
public sealed class AgentService(
    IUserDefinedAgentRepository store,
    AgentRegistry registry,
    AgentRuntimeInstaller installer,
    ILogger<AgentService>? logger = null)
{
    private static readonly TimeSpan runtimeModelCacheDuration = TimeSpan.FromMinutes(2);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTimeOffset ExpiresAt, AgentModelCatalog Catalog)> _modelCatalogCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 确认数据库里已经初始化了默认的 Peony Agent 配置。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>检查任务；缺少默认配置时会抛出异常提醒先运行迁移程序。</returns>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<UserDefinedAgent> agents = await store.ListUserDefinedAgentsAsync(cancellationToken).ConfigureAwait(false);
        if (!agents.Any(agent => string.Equals(agent.Id, "peony-agent", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("The default Peony definition is missing. Run PeonyAI.Migrator before starting the API.");
        }
    }

    /// <summary>
    /// 获取当前可用的所有智能体列表，包括内置、外部运行时和自定义智能体。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>汇总后的智能体目录；如果用户修改过默认 Peony Agent 的名称、简介或配色，会一并反映在列表中。</returns>
    public async Task<AgentCatalog> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<AgentRegisterStatus> adapters = await registry.GetStatusesAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<UserDefinedAgent> userDefinedAgents = await store.ListUserDefinedAgentsAsync(cancellationToken).ConfigureAwait(false);
        UserDefinedAgent? definition = userDefinedAgents.FirstOrDefault(agent => agent.Id == "peony-agent");
        return new AgentCatalog(adapters.Select(status =>
        {
            (string? customPath, string? resolvedPath) = installer.GetExecutablePaths(status.Descriptor.Id);
            AgentRegisterStatus enriched = status.Descriptor.Id == "peony" && definition is not null
                ? status with
                {
                    Descriptor = status.Descriptor with
                    {
                        DisplayName = definition.Name,
                        Description = definition.Description,
                        AccentColor = definition.AccentColor,
                    },
                }
                : status;
            return enriched with
            {
                CustomExecutablePath = customPath,
                ResolvedExecutablePath = resolvedPath,
            };
        }).ToArray(), userDefinedAgents);
    }

    /// <summary>
    /// 获取指定智能体的模型选择策略以及外部运行时本机可用的自有模型列表（带短时缓存）。
    /// </summary>
    /// <param name="id">智能体编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>模型选择策略与运行时自有模型目录。</returns>
    public Task<AgentModelCatalog> GetModelCatalogAsync(string id, CancellationToken cancellationToken = default) =>
        this.GetModelCatalogAsync(id, forceRefresh: false, cancellationToken);

    /// <summary>
    /// 获取指定智能体的模型选择策略以及外部运行时本机可用的自有模型列表，可选绕过缓存强制重新探测。
    /// </summary>
    /// <param name="id">智能体编号。</param>
    /// <param name="forceRefresh">为 <see langword="true"/> 时忽略短时缓存并重新查询本机运行时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>模型选择策略与运行时自有模型目录。</returns>
    public async Task<AgentModelCatalog> GetModelCatalogAsync(string id, bool forceRefresh, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        string normalizedId = NormalizeAgentId(id);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (!forceRefresh
            && this._modelCatalogCache.TryGetValue(normalizedId, out (DateTimeOffset ExpiresAt, AgentModelCatalog Catalog) cached)
            && cached.ExpiresAt > now)
        {
            return cached.Catalog;
        }

        IAgentAdapter? adapter = registry.FindById(normalizedId);
        if (adapter is null && string.Equals(normalizedId, "peony-agent", StringComparison.OrdinalIgnoreCase))
        {
            adapter = registry.FindById("peony");
        }

        AgentModelCatalog catalog;
        bool shouldCache = true;
        if (adapter is IRuntimeModelCatalogProvider provider)
        {
            IReadOnlyList<AgentRuntimeModelInfo> models = [];
            if (provider.ModelSelectionPolicy != AgentModelSelectionPolicy.PeonyOnly)
            {
                try
                {
                    models = await provider.ListRuntimeModelsAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Failed to list runtime models for agent {AgentId}.", normalizedId);
                    models = [];
                }

                // 外部运行时未能加载出模型时不缓存空列表，避免首次超时或刚登录前的失败锁死 2 分钟。
                shouldCache = models.Count > 0;
            }

            catalog = new AgentModelCatalog(
                normalizedId,
                provider.ModelSelectionPolicy,
                models,
                provider.DefaultReasoningEfforts,
                provider.SupportedModelRoles);
        }
        else
        {
            catalog = new AgentModelCatalog(
                normalizedId,
                AgentModelSelectionPolicy.PeonyOnly,
                [],
                [AgentReasoningEffort.None, AgentReasoningEffort.Low, AgentReasoningEffort.Medium, AgentReasoningEffort.High, AgentReasoningEffort.ExtraHigh],
                []);
        }

        if (shouldCache)
        {
            this._modelCatalogCache[normalizedId] = (now.Add(runtimeModelCacheDuration), catalog);
        }

        return catalog;
    }

    /// <summary>
    /// 清除指定智能体的运行时模型目录缓存，确保下次查询立即重新探测本机运行时。
    /// </summary>
    /// <param name="id">智能体编号。</param>
    public void InvalidateModelCatalog(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        this._modelCatalogCache.TryRemove(NormalizeAgentId(id), out _);
    }

    /// <summary>
    /// 检查各个外部智能体运行时是否有新版本可更新。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按智能体编号汇总的版本检查结果。</returns>
    public async Task<IReadOnlyDictionary<string, IntegratedAgentUpdateCheckResult>> CheckUpdatesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<AgentRegisterStatus> adapters = await registry.GetStatusesAsync(cancellationToken).ConfigureAwait(false);
        return await installer.CheckUpdatesAsync(adapters, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 安装或升级指定的外部智能体运行时，并在成功后自动刷新该智能体的模型目录缓存。
    /// </summary>
    /// <param name="id">外部智能体编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>安装结果。</returns>
    public async Task<IntegratedAgentInstallResult> InstallAsync(string id, CancellationToken cancellationToken = default)
    {
        IntegratedAgentInstallResult result = await installer.InstallLatestAsync(id, cancellationToken).ConfigureAwait(false);
        if (result.Success)
        {
            this.InvalidateModelCatalog(id);
        }

        return result;
    }

    /// <summary>
    /// 设置或清除指定外部智能体的自定义本机 CLI 可执行文件路径，并立即刷新可用性与模型目录缓存。
    /// </summary>
    /// <param name="id">外部智能体编号。</param>
    /// <param name="executablePath">可执行文件绝对路径；为空或仅含空白时恢复自动探测。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>更新后的智能体注册状态或验证错误。</returns>
    public async Task<OperationResult<AgentRegisterStatus>> SetExecutablePathAsync(
        string id,
        string? executablePath,
        CancellationToken cancellationToken = default)
    {
        OperationResult<(string? CustomPath, string? ResolvedPath)> update = await installer
            .SetCustomExecutablePathAsync(id, executablePath, cancellationToken)
            .ConfigureAwait(false);
        if (update.Error is not null)
        {
            return new(null, update.Error);
        }

        this.InvalidateModelCatalog(id);

        IAgentAdapter? adapter = registry.FindById(id);
        if (adapter is null)
        {
            return new(null, IsMissing: true);
        }

        AgentAvailability availability = await adapter.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        return new(new AgentRegisterStatus(
            adapter.Descriptor,
            availability,
            update.Value.CustomPath,
            update.Value.ResolvedPath));
    }

    private static string NormalizeAgentId(string id) =>
        string.Equals(id, "peony", StringComparison.OrdinalIgnoreCase) ? "peony-agent" : id.Trim();

    /// <summary>
    /// 创建一个新的自定义智能体。
    /// </summary>
    /// <param name="agent">智能体配置；未填写编号时会自动生成新编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的智能体配置。</returns>
    public Task<UserDefinedAgent> CreateUserDefinedAsync(UserDefinedAgent agent, CancellationToken cancellationToken = default)
    {
        UserDefinedAgent normalized = string.IsNullOrWhiteSpace(agent.Id)
            ? agent with { Id = $"custom-{Guid.CreateVersion7():N}" }
            : agent;
        return this.SaveUserDefinedAsync(normalized, cancellationToken);
    }

    /// <summary>
    /// 更新指定的自定义智能体（也可用于修改默认 Peony Agent 的配置）。
    /// </summary>
    /// <param name="id">要修改的智能体编号。</param>
    /// <param name="agent">新的智能体配置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的智能体配置。</returns>
    public Task<UserDefinedAgent> UpdateUserDefinedAsync(string id, UserDefinedAgent agent, CancellationToken cancellationToken = default) =>
        this.SaveUserDefinedAsync(agent with { Id = id }, cancellationToken);

    /// <summary>
    /// 删除指定的自定义智能体。
    /// </summary>
    /// <param name="id">要删除的智能体编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>删除成功返回 <see langword="true"/>；如果是内置默认 Peony Agent 或找不到该智能体则返回 <see langword="false"/>。</returns>
    public Task<bool> DeleteUserDefinedAsync(string id, CancellationToken cancellationToken = default) =>
        // 内置默认的 peony-agent 受保护，不允许删除。
        string.Equals(id, "peony-agent", StringComparison.OrdinalIgnoreCase)
            ? Task.FromResult(false)
            : store.DeleteUserDefinedAgentAsync(id, cancellationToken);

    private Task<UserDefinedAgent> SaveUserDefinedAsync(UserDefinedAgent agent, CancellationToken cancellationToken = default)
    {
        // 智能体必须有非空名称，否则拒绝保存。
        if (string.IsNullOrWhiteSpace(agent.Name))
        {
            throw new OperationValidationException(PeonyErrors.AgentNameRequired, "The agent name is required.", nameof(agent));
        }

        return store.UpsertUserDefinedAgentAsync(agent, cancellationToken);
    }
}
