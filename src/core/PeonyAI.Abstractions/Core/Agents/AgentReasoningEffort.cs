// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示单轮对话请求期望的模型推理深度。
/// </summary>
public enum AgentReasoningEffort
{
    /// <summary>
    /// 尽量关闭扩展推理，追求最快响应。
    /// </summary>
    None = 0,

    /// <summary>
    /// 低推理深度，适合简单任务。
    /// </summary>
    Low = 1,

    /// <summary>
    /// 中等推理深度，兼顾质量与速度。
    /// </summary>
    Medium = 2,

    /// <summary>
    /// 高推理深度，适合复杂分析与编码。
    /// </summary>
    High = 3,

    /// <summary>
    /// 极高推理深度，对应 OpenAI/Codex/Copilot 的 <c>xhigh</c> 或 Claude 的 <c>max</c>。
    /// </summary>
    ExtraHigh = 4,
}
