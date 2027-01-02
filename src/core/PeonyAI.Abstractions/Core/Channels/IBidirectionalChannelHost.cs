// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 双向长连接通道宿主契约（由支持入站操控的通道插件实现，如 Slack Socket Mode、飞书长连接、钉钉 Stream）。
/// </summary>
public interface IBidirectionalChannelHost
{
    /// <summary>
    /// 建立并维护该通道的双向长连接，直到 <paramref name="cancellationToken"/> 取消。
    /// </summary>
    /// <param name="channel">通道非敏感配置。</param>
    /// <param name="secrets">通道敏感凭据。</param>
    /// <param name="onMessage">收到标准化用户消息时的异步回调。</param>
    /// <param name="onApprovalAction">收到标准化审批按钮交互时的异步回调。</param>
    /// <param name="onStatusChanged">连接状态变化时的回调（用于前端实时展示在线/重连/错误状态）。</param>
    /// <param name="cancellationToken">停止连接的取消令牌。</param>
    /// <returns>长连接运行任务。</returns>
    Task RunAsync(
        ChannelConfig channel,
        IReadOnlyDictionary<string, string> secrets,
        Func<InboundChannelMessage, CancellationToken, Task> onMessage,
        Func<InboundApprovalAction, CancellationToken, Task> onApprovalAction,
        Action<ChannelConnectionStatus> onStatusChanged,
        CancellationToken cancellationToken);
}
