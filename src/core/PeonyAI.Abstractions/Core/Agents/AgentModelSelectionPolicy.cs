// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示智能体在对话窗口中的模型选择策略。
/// </summary>
public enum AgentModelSelectionPolicy
{
    /// <summary>
    /// 必须选用 Peony 中已配置的 AI 模型（如 Peony、自定义智能体、Pi Agent）。
    /// </summary>
    PeonyOnly = 0,

    /// <summary>
    /// 可在外部运行时自有模型与 Peony 配置的 AI 模型之间切换（如 Codex、Claude Code、GitHub Copilot）。
    /// </summary>
    RuntimeOrPeony = 1,

    /// <summary>
    /// 仅支持外部运行时账号自带模型，不支持自定义模型（如 Google Antigravity）。
    /// </summary>
    RuntimeOnly = 2,
}
