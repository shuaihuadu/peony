// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PeonyAI;

/// <summary>
/// 统一处理所有双向消息通道的入站用户消息与审批回调：执行白名单鉴权、解析斜杠指令、维护会话绑定、触发智能体执行并将流式结果与审批卡片回传至外部平台。
/// </summary>
public sealed class ChannelSessionRouter(
    IChannelRepository channelRepository,
    IChannelBindingRepository bindingRepository,
    ChannelRegistry channelRegistry,
    IChannelSecretStore secretStore,
    IFolderRepository folders,
    WorkspaceService workspaceService,
    IProfileRepository profiles,
    ITaskRepository tasks,
    AgentResolver agentResolver,
    AgentRegistry agentRegistry,
    TaskExecutionCoordinator coordinator,
    IApprovalBroker approvalBroker,
    ILogger<ChannelSessionRouter>? logger = null)
{
    private readonly ILogger<ChannelSessionRouter> _logger = logger ?? NullLogger<ChannelSessionRouter>.Instance;

    /// <summary>
    /// 处理来自任意双向通道的一条标准化用户消息。
    /// </summary>
    /// <param name="message">标准化入站消息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task HandleInboundMessageAsync(InboundChannelMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ChannelConfig? channel = await channelRepository.GetChannelAsync(message.ChannelId, cancellationToken).ConfigureAwait(false);
        if (channel is null || !channel.Enabled || !channel.EnableBidirectional)
        {
            return;
        }

        if (!IsSenderAllowed(channel, message.SenderId))
        {
            this._logger.LogWarning("Rejected inbound message on channel {ChannelId} from unauthorized sender {SenderId}.", channel.Id, message.SenderId);
            return;
        }

        string text = message.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        string threadKey = message.ExternalThreadId?.Trim() ?? string.Empty;
        IChannelProvider? provider = channelRegistry.FindProvider(channel.ProviderType);
        IOutboundChannelSender? sender = provider?.OutboundSender;
        IReadOnlyDictionary<string, string> secrets = secretStore.GetSecrets(channel.Id);

        if (text.StartsWith('/'))
        {
            bool handled = await this.TryHandleCommandAsync(channel, sender, secrets, message, threadKey, text, cancellationToken).ConfigureAwait(false);
            if (handled)
            {
                return;
            }
        }

        await this.RunAgentTurnAsync(channel, sender, secrets, message, threadKey, text, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 处理用户在外部消息平台点击审批交互按钮回传的决策。
    /// </summary>
    /// <param name="action">标准化审批动作。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task HandleApprovalActionAsync(InboundApprovalAction action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        ChannelConfig? channel = await channelRepository.GetChannelAsync(action.ChannelId, cancellationToken).ConfigureAwait(false);
        if (channel is null || !channel.Enabled || !channel.EnableBidirectional)
        {
            return;
        }

        if (!IsSenderAllowed(channel, action.SenderId))
        {
            this._logger.LogWarning("Rejected approval action on channel {ChannelId} from unauthorized sender {SenderId}.", channel.Id, action.SenderId);
            return;
        }

        bool resolved = approvalBroker.SubmitDecision(action.ApprovalId, new ApprovalDecision(action.Action, $"via:{channel.ProviderType}"));
        IChannelProvider? provider = channelRegistry.FindProvider(channel.ProviderType);
        if (provider?.OutboundSender is { } sender)
        {
            string label = action.Action switch
            {
                ApprovalAction.AllowOnce => "已允许本次执行",
                ApprovalAction.AllowSession => "已允许本会话同类操作",
                _ => "已拒绝执行",
            };
            string body = resolved ? label : "该审批请求已处理或已过期。";
            await sender.SendAsync(
                channel,
                secretStore.GetSecrets(channel.Id),
                new OutboundNotificationMessage("审批结果", body, resolved ? "info" : "warning", action.ExternalChatId, action.ExternalThreadId),
                cancellationToken).ConfigureAwait(false);
        }
    }

    internal static bool IsSenderAllowed(ChannelConfig channel, string? senderId)
    {
        if (string.IsNullOrWhiteSpace(senderId) || channel.AllowedUserIds.Count == 0)
        {
            return false;
        }

        string trimmed = senderId.Trim();
        return channel.AllowedUserIds.Any(id => string.Equals(id, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> TryHandleCommandAsync(
        ChannelConfig channel,
        IOutboundChannelSender? sender,
        IReadOnlyDictionary<string, string> secrets,
        InboundChannelMessage message,
        string threadKey,
        string text,
        CancellationToken cancellationToken)
    {
        string[] parts = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string cmd = parts[0].ToLowerInvariant();
        string arg = parts.Length > 1 ? parts[1] : string.Empty;

        switch (cmd)
        {
            case "/help":
            {
                string agents = string.Join(", ", agentRegistry.ListAdapters().Select(static a => a.Descriptor.Id));
                await SendReplyAsync(
                    sender, channel, secrets, message.ExternalChatId, message.ExternalThreadId,
                    "Peony 远程指令",
                    $"可用指令：\n• `/new` — 重置当前线程并开启新对话\n• `/agent <id>` — 切换当前会话使用的智能体（可用：{agents}）\n• `/stop` — 中断当前正在执行的任务\n• `/status` — 查看当前会话绑定的任务与智能体\n• `/approve <id>` / `/deny <id>` — 文本方式确认审批",
                    cancellationToken).ConfigureAwait(false);
                return true;
            }

            case "/new":
            {
                await bindingRepository.DeleteBindingAsync(channel.Id, message.ExternalChatId, threadKey, cancellationToken).ConfigureAwait(false);
                await SendReplyAsync(
                    sender, channel, secrets, message.ExternalChatId, message.ExternalThreadId,
                    "已开启新会话",
                    "下一条消息将在全新任务上下文中执行。",
                    cancellationToken).ConfigureAwait(false);
                return true;
            }

            case "/stop":
            {
                ChannelBinding? existing = await bindingRepository.FindBindingAsync(channel.Id, message.ExternalChatId, threadKey, cancellationToken).ConfigureAwait(false);
                bool cancelled = existing is not null && coordinator.Cancel(existing.TaskId);
                await SendReplyAsync(
                    sender, channel, secrets, message.ExternalChatId, message.ExternalThreadId,
                    "中断任务",
                    cancelled ? "已发送停止信号，正在取消当前任务。" : "当前线程没有正在运行中的任务。",
                    cancellationToken).ConfigureAwait(false);
                return true;
            }

            case "/status":
            {
                ChannelBinding? existing = await bindingRepository.FindBindingAsync(channel.Id, message.ExternalChatId, threadKey, cancellationToken).ConfigureAwait(false);
                string statusText = existing is null
                    ? $"尚未创建会话。默认智能体：`{channel.DefaultAgentId ?? "peony"}`，权限模式：`{channel.ExecutionMode}`。"
                    : $"当前任务：`{existing.TaskId}`\n当前智能体：`{existing.AgentId}`\n权限模式：`{channel.ExecutionMode}`";
                await SendReplyAsync(
                    sender, channel, secrets, message.ExternalChatId, message.ExternalThreadId,
                    "当前会话状态",
                    statusText,
                    cancellationToken).ConfigureAwait(false);
                return true;
            }

            case "/agent":
            {
                if (string.IsNullOrWhiteSpace(arg))
                {
                    string agents = string.Join(", ", agentRegistry.ListAdapters().Select(static a => a.Descriptor.Id));
                    await SendReplyAsync(
                        sender, channel, secrets, message.ExternalChatId, message.ExternalThreadId,
                        "切换智能体",
                        $"请指定智能体标识，例如 `/agent codex`。可用运行时：{agents}",
                        cancellationToken).ConfigureAwait(false);
                    return true;
                }

                (IAgentAdapter? resolvedAdapter, _, _) = await agentResolver.ResolveAsync(arg, cancellationToken).ConfigureAwait(false);
                if (resolvedAdapter is null)
                {
                    await SendReplyAsync(
                        sender, channel, secrets, message.ExternalChatId, message.ExternalThreadId,
                        "切换失败",
                        $"未找到智能体 `{arg}`。",
                        cancellationToken).ConfigureAwait(false);
                    return true;
                }

                ChannelBinding? existing = await bindingRepository.FindBindingAsync(channel.Id, message.ExternalChatId, threadKey, cancellationToken).ConfigureAwait(false);
                if (existing is not null)
                {
                    await bindingRepository.UpsertBindingAsync(existing with { AgentId = arg }, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await channelRepository.UpsertChannelAsync(channel with { DefaultAgentId = arg }, cancellationToken).ConfigureAwait(false);
                }

                await SendReplyAsync(
                    sender, channel, secrets, message.ExternalChatId, message.ExternalThreadId,
                    "已切换智能体",
                    $"后续消息将使用 `{arg}` 执行。",
                    cancellationToken).ConfigureAwait(false);
                return true;
            }

            case "/approve":
            case "/deny":
            {
                if (Guid.TryParse(arg, out Guid approvalId))
                {
                    ApprovalAction decision = cmd == "/approve" ? ApprovalAction.AllowOnce : ApprovalAction.Deny;
                    await this.HandleApprovalActionAsync(
                        new InboundApprovalAction(channel.Id, message.ExternalChatId, message.ExternalThreadId, message.SenderId, approvalId, decision),
                        cancellationToken).ConfigureAwait(false);
                    return true;
                }

                return false;
            }

            default:
                return false;
        }
    }

    private async Task RunAgentTurnAsync(
        ChannelConfig channel,
        IOutboundChannelSender? sender,
        IReadOnlyDictionary<string, string> secrets,
        InboundChannelMessage message,
        string threadKey,
        string prompt,
        CancellationToken cancellationToken)
    {
        FolderInfo folder = await this.ResolveWorkspaceFolderAsync(channel, cancellationToken).ConfigureAwait(false);
        ChannelBinding? binding = await bindingRepository.FindBindingAsync(channel.Id, message.ExternalChatId, threadKey, cancellationToken).ConfigureAwait(false);
        string agentId = binding?.AgentId ?? channel.DefaultAgentId ?? "peony";

        (IAgentAdapter? adapter, string? defaultProviderId, string? defaultModelId) =
            await agentResolver.ResolveAsync(agentId, cancellationToken).ConfigureAwait(false);
        if (adapter is null)
        {
            await SendReplyAsync(
                sender, channel, secrets, message.ExternalChatId, message.ExternalThreadId,
                "智能体不可用",
                $"无法解析智能体 `{agentId}`，请在桌面端检查配置。",
                cancellationToken).ConfigureAwait(false);
            return;
        }

        TaskRecord? task = binding is not null
            ? await tasks.GetTaskAsync(binding.TaskId, cancellationToken).ConfigureAwait(false)
            : null;

        if (task is null)
        {
            string title = BuildTaskTitle(channel.ProviderType, prompt);
            task = await tasks.CreateTaskAsync(folder.Id, title, agentId, channel.ExecutionMode, "running", cancellationToken).ConfigureAwait(false);
            await bindingRepository.UpsertBindingAsync(
                new ChannelBinding(Guid.CreateVersion7(), channel.Id, message.ExternalChatId, threadKey, task.Id, agentId, DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(false);
        }

        IReadOnlyList<UserProfile> allProfiles = await profiles.ListProfilesAsync(cancellationToken).ConfigureAwait(false);
        UserProfile? activeProfile = allProfiles.FirstOrDefault(static p => p.IsActive) ?? allProfiles.FirstOrDefault();
        string? profileContext = activeProfile is null
            ? null
            : $"{activeProfile.Name} ({activeProfile.Role}, tone={activeProfile.Tone}): {activeProfile.Bio}";

        AgentRunRequest request = new(
            task.Id,
            folder.Path,
            prompt,
            channel.ExecutionMode,
            defaultProviderId,
            defaultModelId,
            profileContext,
            task.ExternalSessionId);

        // 在后台监听该任务的审批事件并转发到外部聊天平台（用户可在手机端点击按钮完成审批）。
        using CancellationTokenSource approvalForwardCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task approvalForwardTask = sender is not null
            ? this.ForwardApprovalsAsync(task.Id, channel, sender, secrets, message.ExternalChatId, message.ExternalThreadId, approvalForwardCts.Token)
            : Task.CompletedTask;

        StringBuilder output = new();
        (string status, string? error) = await coordinator
            .RunAsync(request, adapter, agentId, delta => output.Append(delta), cancellationToken)
            .ConfigureAwait(false);

        await approvalForwardCts.CancelAsync().ConfigureAwait(false);
        try
        {
            await approvalForwardTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected when the run finishes.
        }

        string replyBody = status == "completed"
            ? (output.Length > 0 ? output.ToString().Trim() : "已完成执行。")
            : $"执行未完成（{status}）：{error ?? "未知错误"}";
        if (replyBody.Length > 3800)
        {
            replyBody = $"{replyBody[..3800]}\n…（内容较长，完整记录请在 Peony 桌面端查看）";
        }

        await SendReplyAsync(
            sender,
            channel,
            secrets,
            message.ExternalChatId,
            message.ExternalThreadId,
            status == "completed" ? string.Empty : "执行异常",
            replyBody,
            CancellationToken.None).ConfigureAwait(false);
    }

    private async Task ForwardApprovalsAsync(
        Guid taskId,
        ChannelConfig channel,
        IOutboundChannelSender sender,
        IReadOnlyDictionary<string, string> secrets,
        string chatId,
        string? threadId,
        CancellationToken cancellationToken)
    {
        HashSet<Guid> forwarded = [];
        try
        {
            await foreach (TaskEventRecord evt in coordinator.SubscribeAsync(taskId, afterSeq: 0, cancellationToken).ConfigureAwait(false))
            {
                if (!string.Equals(evt.EventType, nameof(ApprovalRequiredEvent), StringComparison.Ordinal))
                {
                    continue;
                }

                ApprovalRequiredEvent? approval = JsonSerializer.Deserialize<ApprovalRequiredEvent>(evt.PayloadJson, JsonDefaults.Web);
                if (approval is null || !forwarded.Add(approval.ApprovalId))
                {
                    continue;
                }

                await sender.SendApprovalPromptAsync(channel, secrets, chatId, threadId, approval, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown when the turn ends.
        }
        catch (Exception ex)
        {
            this._logger.LogWarning("Failed to forward approval event to channel {ChannelId}: {ErrorType}.", channel.Id, ex.GetType().Name);
        }
    }

    private async Task<FolderInfo> ResolveWorkspaceFolderAsync(ChannelConfig channel, CancellationToken cancellationToken)
    {
        if (channel.DefaultFolderId is Guid folderId)
        {
            FolderInfo? configured = await folders.GetFolderAsync(folderId, cancellationToken).ConfigureAwait(false);
            if (configured is not null && Directory.Exists(configured.Path))
            {
                return configured;
            }
        }

        FolderInfo? defaultWorkspace = await workspaceService.GetDefaultWorkspaceAsync(cancellationToken).ConfigureAwait(false);
        if (defaultWorkspace is not null)
        {
            return defaultWorkspace;
        }

        string fallbackPath = Path.Combine(Path.GetTempPath(), "peonyai-channel-workspace");
        Directory.CreateDirectory(fallbackPath);
        return await folders.UpsertFolderAsync(fallbackPath, "Default Workspace", cancellationToken).ConfigureAwait(false);
    }

    private static string BuildTaskTitle(string providerType, string prompt)
    {
        string cleaned = prompt.Trim().ReplaceLineEndings(" ");
        string prefix = $"[{providerType}] ";
        return cleaned.Length > 60 ? $"{prefix}{cleaned[..60]}…" : $"{prefix}{cleaned}";
    }

    private static Task SendReplyAsync(
        IOutboundChannelSender? sender,
        ChannelConfig channel,
        IReadOnlyDictionary<string, string> secrets,
        string chatId,
        string? threadId,
        string title,
        string body,
        CancellationToken cancellationToken)
    {
        if (sender is null)
        {
            return Task.CompletedTask;
        }

        return sender.SendAsync(
            channel,
            secrets,
            new OutboundNotificationMessage(title, body, "info", chatId, threadId),
            cancellationToken);
    }
}
