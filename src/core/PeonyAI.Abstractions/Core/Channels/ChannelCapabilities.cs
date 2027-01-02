// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述一种消息通道插件支持的能力边界，供核心编排与桌面端表单按能力渲染。
/// </summary>
/// <param name="SupportsOutboundNotification">是否支持单向消息推送（如定时任务结果通知）。</param>
/// <param name="SupportsInboundCommands">是否支持接收用户消息并远程操控智能体。</param>
/// <param name="SupportsInteractiveApproval">是否支持在外部消息平台内交互式确认审批请求。</param>
/// <param name="SupportsThreads">是否支持按线程隔离多轮对话上下文。</param>
public sealed record ChannelCapabilities(
    bool SupportsOutboundNotification,
    bool SupportsInboundCommands,
    bool SupportsInteractiveApproval,
    bool SupportsThreads);
