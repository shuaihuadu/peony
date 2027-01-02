// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 单向出站推送发送器契约（由各通道插件实现）。
/// </summary>
public interface IOutboundChannelSender
{
    /// <summary>
    /// 向外部消息平台发送一条标准化通知或回复。
    /// </summary>
    /// <param name="channel">通道非敏感配置。</param>
    /// <param name="secrets">通道对应的进程内敏感凭据键值（键名与 <see cref="ChannelFieldDescriptor.Key"/> 一致）。</param>
    /// <param name="message">待发送的通知内容。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>发送结果。</returns>
    Task<ChannelSendResult> SendAsync(
        ChannelConfig channel,
        IReadOnlyDictionary<string, string> secrets,
        OutboundNotificationMessage message,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 向外部消息平台发送一条带交互确认入口的审批请求消息；不支持交互按钮的平台可降级为文本提示。
    /// </summary>
    /// <param name="channel">通道非敏感配置。</param>
    /// <param name="secrets">通道敏感凭据。</param>
    /// <param name="chatId">目标会话 ID。</param>
    /// <param name="threadId">目标线程 ID。</param>
    /// <param name="approval">待确认的审批事件。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>发送结果。</returns>
    Task<ChannelSendResult> SendApprovalPromptAsync(
        ChannelConfig channel,
        IReadOnlyDictionary<string, string> secrets,
        string chatId,
        string? threadId,
        ApprovalRequiredEvent approval,
        CancellationToken cancellationToken = default) =>
        this.SendAsync(
            channel,
            secrets,
            new OutboundNotificationMessage(
                $"需要确认：{approval.Title}",
                $"{approval.Description}\n\n请回复 `/approve {approval.ApprovalId:N}` 允许或 `/deny {approval.ApprovalId:N}` 拒绝。",
                "warning",
                chatId,
                threadId),
            cancellationToken);
}
