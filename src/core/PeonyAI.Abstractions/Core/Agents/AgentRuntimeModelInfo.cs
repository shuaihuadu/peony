// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示外部智能体运行时自身暴露的一个可用模型及其推理深度能力。
/// </summary>
/// <param name="Id">获取传给运行时的模型标识。</param>
/// <param name="DisplayName">获取展示在界面中的模型名称。</param>
/// <param name="Description">获取可选的模型来源或补充说明。</param>
/// <param name="SupportedReasoningEfforts">获取该模型支持的推理深度列表；为空时由界面按默认规则展示。</param>
/// <param name="DefaultReasoningEffort">获取该模型的默认推理深度（如有）。</param>
public sealed record AgentRuntimeModelInfo(
    string Id,
    string DisplayName,
    string? Description = null,
    IReadOnlyList<AgentReasoningEffort>? SupportedReasoningEfforts = null,
    AgentReasoningEffort? DefaultReasoningEffort = null);
