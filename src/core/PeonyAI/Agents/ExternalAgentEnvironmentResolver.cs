// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 根据任务所选模型提供方，通过 DI 注册的 <see cref="IAgentEnvironmentStrategy"/> 策略集合为外部智能体运行时解析并合并子进程环境变量。
/// </summary>
public sealed class ExternalAgentEnvironmentResolver
{
    private readonly IModelProviderRepository _store;
    private readonly IReadOnlyList<IAgentEnvironmentStrategy> _strategies;

    /// <summary>
    /// 使用由依赖注入提供的外部运行时环境变量策略集合初始化解析器。
    /// </summary>
    /// <param name="store">工作空间模型提供方持久化契约。</param>
    /// <param name="strategies">已注册的外部运行时环境变量策略集合。</param>
    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public ExternalAgentEnvironmentResolver(
        IModelProviderRepository store,
        IEnumerable<IAgentEnvironmentStrategy> strategies)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(strategies);
        this._store = store;
        this._strategies = [.. strategies];
    }

    /// <summary>
    /// 使用默认内置策略集合初始化解析器（便于单元测试或独立实例化场景）。
    /// </summary>
    /// <param name="store">工作空间模型提供方持久化契约。</param>
    /// <param name="secretStore">进程内模型密钥存储。</param>
    /// <param name="hostEndpoint">本地宿主监听地址与认证令牌。</param>
    /// <param name="strategies">可选的自定义策略集合；非空时优先于内置默认策略匹配。</param>
    /// <param name="connectionResolver">可选的模型连接与短期访问令牌解析器。</param>
    public ExternalAgentEnvironmentResolver(
        IModelProviderRepository store,
        IModelSecretStore secretStore,
        HostRuntimeEndpoint hostEndpoint,
        IEnumerable<IAgentEnvironmentStrategy>? strategies = null,
        ModelConnectionResolver? connectionResolver = null)
        : this(
            store,
            BuildDefaultStrategies(store, secretStore, hostEndpoint, strategies, connectionResolver))
    {
    }

    /// <summary>
    /// 为目标外部智能体执行请求解析并合并所需的子进程环境变量。
    /// </summary>
    /// <param name="agentId">目标智能体标识。</param>
    /// <param name="request">任务执行请求。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>合并后的环境变量字典；无需注入时返回原请求环境变量。</returns>
    public async Task<IReadOnlyDictionary<string, string>?> ResolveAsync(
        string agentId,
        AgentRunRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        IAgentEnvironmentStrategy? strategy = this._strategies.FirstOrDefault(s => s.CanHandle(agentId));
        if (strategy is null)
        {
            return request.EnvironmentVariables;
        }

        if (string.IsNullOrWhiteSpace(request.ModelProviderId) && !strategy.AutoFallbackToDefaultProvider)
        {
            return request.EnvironmentVariables;
        }

        IReadOnlyList<ModelProviderConfig> providers = await this._store.ListModelProvidersAsync(cancellationToken).ConfigureAwait(false);
        // 若任务显式指定了模型提供方，则严格按编号查找；仅在策略要求必选 Peony 模型时自动回退到第一个已启用模型。
        ModelProviderConfig? provider = !string.IsNullOrWhiteSpace(request.ModelProviderId)
            ? providers.FirstOrDefault(p => string.Equals(p.Id, request.ModelProviderId, StringComparison.OrdinalIgnoreCase))
            : providers.FirstOrDefault(static p => p.Enabled);
        if (provider is null)
        {
            return request.EnvironmentVariables;
        }

        IReadOnlyDictionary<string, string>? strategyEnv = await strategy
            .BuildEnvironmentAsync(provider, request, cancellationToken).ConfigureAwait(false);
        if (strategyEnv is null || strategyEnv.Count == 0)
        {
            return request.EnvironmentVariables;
        }

        Dictionary<string, string> resolved = new(strategyEnv, StringComparer.Ordinal);
        if (request.EnvironmentVariables is not null)
        {
            foreach (KeyValuePair<string, string> pair in request.EnvironmentVariables)
            {
                resolved[pair.Key] = pair.Value;
            }
        }

        return resolved;
    }

    private static List<IAgentEnvironmentStrategy> BuildDefaultStrategies(
        IModelProviderRepository store,
        IModelSecretStore secretStore,
        HostRuntimeEndpoint hostEndpoint,
        IEnumerable<IAgentEnvironmentStrategy>? customStrategies,
        ModelConnectionResolver? connectionResolver)
    {
        List<IAgentEnvironmentStrategy> list = [];
        if (customStrategies is not null)
        {
            list.AddRange(customStrategies);
        }

        list.Add(new ClaudeCodeEnvironmentStrategy(secretStore, hostEndpoint, store));
        list.Add(new PiAgentEnvironmentStrategy(secretStore, hostEndpoint));
        list.Add(new GithubCopilotEnvironmentStrategy(secretStore, hostEndpoint));
        list.Add(new CodexEnvironmentStrategy(secretStore, connectionResolver));
        return list;
    }
}
