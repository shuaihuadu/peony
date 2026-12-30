// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 由智能体适配器按需实现，声明模型选择策略并查询外部运行时本机可用的自有模型列表。
/// </summary>
public interface IRuntimeModelCatalogProvider
{
    /// <summary>
    /// 获取该智能体在对话窗口中的模型选择策略。
    /// </summary>
    AgentModelSelectionPolicy ModelSelectionPolicy { get; }

    /// <summary>
    /// 获取该智能体在所选模型未单独声明档位时的默认支持推理档位；返回空列表表示隐藏推理滑块。
    /// </summary>
    IReadOnlyList<AgentReasoningEffort> DefaultReasoningEfforts { get; }

    /// <summary>
    /// 获取该智能体在使用自定义模型时支持按角色单独分配的槽位列表（如 <see cref="AgentModelRoles.Auxiliary"/>、<see cref="AgentModelRoles.Subagent"/>）；
    /// 返回空列表表示不需要额外角色模型分工。
    /// </summary>
    IReadOnlyList<string> SupportedModelRoles => [];

    /// <summary>
    /// 查询该智能体本机运行时当前可用的自有模型列表。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>可用模型列表；未登录、未配置或运行时不支持枚举时返回空列表。</returns>
    Task<IReadOnlyList<AgentRuntimeModelInfo>> ListRuntimeModelsAsync(CancellationToken cancellationToken = default);
}
