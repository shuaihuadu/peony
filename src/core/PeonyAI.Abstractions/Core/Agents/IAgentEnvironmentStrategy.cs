// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示为特定外部智能体运行时解析模型提供方环境变量的策略接口。
/// </summary>
public interface IAgentEnvironmentStrategy
{
    /// <summary>
    /// 获取一个值，指示在任务未显式指定 <c>ModelProviderId</c> 时是否自动回退到第一个已启用的 Peony AI 模型。
    /// </summary>
    bool AutoFallbackToDefaultProvider => false;

    /// <summary>
    /// 判断当前策略是否适用于指定智能体标识。
    /// </summary>
    /// <param name="agentId">目标智能体标识。</param>
    /// <returns>匹配返回 <see langword="true"/>。</returns>
    bool CanHandle(string agentId);

    /// <summary>
    /// 根据所选模型提供方与任务请求构造需要注入的环境变量集合。
    /// </summary>
    /// <param name="provider">目标模型提供方配置。</param>
    /// <param name="request">任务执行请求。</param>
    /// <returns>需注入的环境变量键值对；无需注入时返回 <see langword="null"/>。</returns>
    IReadOnlyDictionary<string, string>? BuildEnvironment(ModelProviderConfig provider, AgentRunRequest request);

    /// <summary>
    /// 异步构造需要注入的环境变量集合（适用于需动态获取短期访问令牌的认证方式）。
    /// </summary>
    /// <param name="provider">目标模型提供方配置。</param>
    /// <param name="request">任务执行请求。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>需注入的环境变量键值对；无需注入时返回 <see langword="null"/>。</returns>
    ValueTask<IReadOnlyDictionary<string, string>?> BuildEnvironmentAsync(
        ModelProviderConfig provider,
        AgentRunRequest request,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(this.BuildEnvironment(provider, request));
}
