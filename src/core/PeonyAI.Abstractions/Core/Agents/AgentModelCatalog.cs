// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示指定智能体在对话窗口中的模型选择策略、默认推理档位与运行时自有模型列表。
/// </summary>
/// <param name="AgentId">获取智能体编号。</param>
/// <param name="Policy">获取该智能体的模型选择策略。</param>
/// <param name="RuntimeModels">获取外部运行时本机可用的自有模型列表；不适用或暂未获取到时为空列表。</param>
/// <param name="DefaultReasoningEfforts">获取该智能体在未指定模型专属档位时的默认支持推理档位；为空列表时隐藏推理滑块。</param>
/// <param name="SupportedModelRoles">获取该智能体在使用自定义模型时支持单独分配的角色槽位列表；为空列表时前端不显示角色分工区。</param>
public sealed record AgentModelCatalog(
    string AgentId,
    AgentModelSelectionPolicy Policy,
    IReadOnlyList<AgentRuntimeModelInfo> RuntimeModels,
    IReadOnlyList<AgentReasoningEffort>? DefaultReasoningEfforts = null,
    IReadOnlyList<string>? SupportedModelRoles = null);
