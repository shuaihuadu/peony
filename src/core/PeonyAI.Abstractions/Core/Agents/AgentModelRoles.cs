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
