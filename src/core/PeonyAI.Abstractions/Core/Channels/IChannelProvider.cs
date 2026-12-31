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

/// <summary>
/// 可插拔消息通道提供方统一入口；每个独立通道项目只需实现本接口并通过 DI 注册即可生效。
/// </summary>
public interface IChannelProvider
{
    /// <summary>获取通道提供方能力与配置表单元数据。</summary>
    ChannelProviderDescriptor Descriptor { get; }

    /// <summary>获取单向出站发送器；不支持出站推送时返回 <see langword="null"/>。</summary>
    IOutboundChannelSender? OutboundSender { get; }

    /// <summary>获取双向长连接宿主；不支持双向操控时返回 <see langword="null"/>。</summary>
    IBidirectionalChannelHost? BidirectionalHost => null;
}

/// <summary>
/// 持久化消息通道配置的仓储契约。
/// </summary>
public interface IChannelRepository
{
    /// <summary>列出全部已配置的消息通道。</summary>
    Task<IReadOnlyList<ChannelConfig>> ListChannelsAsync(CancellationToken cancellationToken = default);

    /// <summary>按标识查询单条消息通道。</summary>
    Task<ChannelConfig?> GetChannelAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>新增或更新一条消息通道配置。</summary>
    Task<ChannelConfig> UpsertChannelAsync(ChannelConfig channel, CancellationToken cancellationToken = default);

    /// <summary>删除指定消息通道及其会话绑定。</summary>
    Task<bool> DeleteChannelAsync(string id, CancellationToken cancellationToken = default);
}

/// <summary>
/// 持久化外部会话/线程与 Peony 本地任务映射的仓储契约。
/// </summary>
public interface IChannelBindingRepository
{
    /// <summary>按通道、外部会话与线程查找已有任务绑定。</summary>
    Task<ChannelBinding?> FindBindingAsync(string channelId, string externalChatId, string externalThreadId, CancellationToken cancellationToken = default);

    /// <summary>新增或更新外部会话与本地任务的绑定关系。</summary>
    Task<ChannelBinding> UpsertBindingAsync(ChannelBinding binding, CancellationToken cancellationToken = default);

    /// <summary>删除指定外部会话/线程的任务绑定（如用户发送 <c>/new</c> 开启新会话）。</summary>
    Task<bool> DeleteBindingAsync(string channelId, string externalChatId, string externalThreadId, CancellationToken cancellationToken = default);
}

/// <summary>
/// 进程内消息通道敏感凭据存储契约（支持每个通道按字段名保存多个密钥，如 <c>botToken</c>、<c>appToken</c>、<c>webhookUrl</c>）。
/// </summary>
public interface IChannelSecretStore
{
    /// <summary>获取指定通道的全部敏感凭据键值副本。</summary>
    IReadOnlyDictionary<string, string> GetSecrets(string channelId);

    /// <summary>设置或清除指定通道的某个敏感凭据字段。</summary>
    void SetSecret(string channelId, string fieldKey, string? secretValue);

    /// <summary>批量替换或更新指定通道的敏感凭据字段。</summary>
    void SetSecrets(string channelId, IReadOnlyDictionary<string, string?> secrets);

    /// <summary>清除指定通道的全部进程内凭据。</summary>
    void ClearChannel(string channelId);

    /// <summary>查询指定通道已配置了哪些敏感字段键名（不回显密文值）。</summary>
    IReadOnlyList<string> ListConfiguredSecretKeys(string channelId);
}
