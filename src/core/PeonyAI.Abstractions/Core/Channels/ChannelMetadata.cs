// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述定时任务执行结果触发外部通知的条件。
/// </summary>
public enum ScheduleNotifyCondition
{
    /// <summary>不发送外部通知。</summary>
    Never = 0,

    /// <summary>仅在执行失败或取消时通知。</summary>
    OnFailure = 1,

    /// <summary>仅在执行成功时通知。</summary>
    OnSuccess = 2,

    /// <summary>无论成功或失败均发送通知。</summary>
    Always = 3,
}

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

/// <summary>
/// 描述消息通道插件配置表单中的单个字段元数据（支持普通字段与加密凭据字段）。
/// </summary>
/// <param name="Key">字段键名（普通字段存入 <c>Options</c>，密钥字段存入系统安全存储）。</param>
/// <param name="LabelZh">简体中文展示名称。</param>
/// <param name="LabelEn">英文展示名称。</param>
/// <param name="Placeholder">输入占位示例。</param>
/// <param name="IsSecret">是否为敏感凭据（仅存系统安全存储，不落数据库）。</param>
/// <param name="RequiredForOutbound">单向推送模式下是否必填。</param>
/// <param name="RequiredForBidirectional">双向操控模式下是否必填。</param>
/// <param name="DescriptionZh">简体中文字段说明。</param>
/// <param name="DescriptionEn">英文字段说明。</param>
public sealed record ChannelFieldDescriptor(
    string Key,
    string LabelZh,
    string LabelEn,
    string? Placeholder = null,
    bool IsSecret = false,
    bool RequiredForOutbound = false,
    bool RequiredForBidirectional = false,
    string? DescriptionZh = null,
    string? DescriptionEn = null);

/// <summary>
/// 描述一个可插拔消息通道提供方的元数据与字段定义。
/// </summary>
/// <param name="ProviderType">提供方唯一类型标识（如 <c>slack</c>、<c>feishu</c>、<c>dingtalk</c>、<c>wecom</c>）。</param>
/// <param name="DisplayName">展示名称（如 <c>Slack</c>）。</param>
/// <param name="DescriptionZh">简体中文简介。</param>
/// <param name="DescriptionEn">英文简介。</param>
/// <param name="Capabilities">该提供方支持的能力集合。</param>
/// <param name="Fields">配置表单字段元数据列表。</param>
public sealed record ChannelProviderDescriptor(
    string ProviderType,
    string DisplayName,
    string DescriptionZh,
    string DescriptionEn,
    ChannelCapabilities Capabilities,
    IReadOnlyList<ChannelFieldDescriptor> Fields);
