// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 传递给系统内置工具提供器的单轮执行上下文。
/// </summary>
/// <param name="Request">当前任务执行请求。</param>
/// <param name="FileGuard">工作区目录边界与备份守卫。</param>
/// <param name="ApprovalBroker">人机确认审批代理。</param>
/// <param name="EmitEvent">向任务实时流发射事件的回调。</param>
public sealed record BuiltInToolExecutionContext(
    AgentRunRequest Request,
    IWorkspaceFileGuard FileGuard,
    IApprovalBroker ApprovalBroker,
    Action<AgentRunEvent> EmitEvent);
