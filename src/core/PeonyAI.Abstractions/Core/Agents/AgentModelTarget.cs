// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 定义外部智能体在多模型分工时可单独指定的标准角色槽位名称。
/// </summary>
public static class AgentModelRoles
{
    /// <summary>
    /// 轻量辅助模型角色（用于标题、摘要、快速检索等后台请求）。
    /// </summary>
    public const string Auxiliary = "auxiliary";

    /// <summary>
    /// 子智能体模型角色（用于派生子任务时使用）。
    /// </summary>
    public const string Subagent = "subagent";
}

/// <summary>
/// 表示分配给特定智能体角色槽位的模型目标。
/// </summary>
/// <param name="ProviderId">获取模型提供方标识。</param>
/// <param name="ModelId">获取可选的模型或部署名称；为空时使用该提供方的默认模型。</param>
public sealed record AgentModelTarget(
    string ProviderId,
    string? ModelId = null);
