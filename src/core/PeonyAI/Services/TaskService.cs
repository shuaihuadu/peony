// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 负责对话任务的创建、追问、目录切换、成果预览与文件恢复。
/// </summary>
/// <param name="tasks">保存任务记录的存储。</param>
/// <param name="folders">保存已登记文件夹的存储。</param>
/// <param name="profileRepository">保存本地用户身份信息的存储。</param>
/// <param name="agentResolver">按编号查找对应智能体和默认模型的服务。</param>
/// <param name="changes">保存文件修改和备份记录的存储。</param>
/// <param name="coordinator">负责启动、取消任务和推送实时事件的协调器。</param>
/// <param name="fileGuard">负责校验文件路径安全与恢复备份文件的保护服务。</param>
/// <param name="events">保存和回放任务过程事件的存储。</param>
public sealed class TaskService(ITaskRepository tasks, IFolderRepository folders, IProfileRepository profileRepository, AgentResolver agentResolver, IFileChangeRepository changes, TaskExecutionCoordinator coordinator, IWorkspaceFileGuard fileGuard, ITaskEventStore events)
{
    private const int MaxTitleLength = 120;
    private readonly TaskArtifactReader _artifactReader = new(tasks, folders, events, fileGuard);
    private readonly TaskFileRestorer _fileRestorer = new(tasks, folders, events, changes, coordinator, fileGuard);

    /// <inheritdoc cref="ITaskRepository.ListTasksAsync" />
    public Task<IReadOnlyList<TaskRecord>> ListAsync(CancellationToken cancellationToken = default) =>
        tasks.ListTasksAsync(cancellationToken);

    /// <inheritdoc cref="ITaskRepository.ListTaskPageAsync" />
    public Task<PagedResult<TaskRecord>> ListPageAsync(int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        tasks.ListTaskPageAsync(pageNumber, pageSize, cancellationToken);

    /// <summary>
    /// 按可选关键词、智能体与工作目录筛选并分页返回任务列表。
    /// </summary>
    /// <param name="pageNumber">从 1 开始的页码。</param>
    /// <param name="pageSize">每页记录数。</param>
    /// <param name="query">可选的标题关键词（不区分大小写）。</param>
    /// <param name="agentId">可选的智能体标识筛选。</param>
    /// <param name="folderId">可选的工作目录标识筛选。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>分页后的任务结果。</returns>
    public async Task<PagedResult<TaskRecord>> ListPageAsync(
        int pageNumber,
        int pageSize,
        string? query,
        string? agentId = null,
        Guid? folderId = null,
        CancellationToken cancellationToken = default)
    {
        string? trimmedQuery = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        string? normalizedAgent = NormalizeFilterAgentId(agentId);
        if (trimmedQuery is null && normalizedAgent is null && folderId is null)
        {
            return await tasks.ListTaskPageAsync(pageNumber, pageSize, cancellationToken).ConfigureAwait(false);
        }

        IReadOnlyList<TaskRecord> all = await tasks.ListTasksAsync(cancellationToken).ConfigureAwait(false);
        List<TaskRecord> filtered = [];
        foreach (TaskRecord item in all)
        {
            if (trimmedQuery is not null
                && !item.Title.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (normalizedAgent is not null
                && !string.Equals(NormalizeFilterAgentId(item.AgentId), normalizedAgent, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (folderId is Guid targetFolder
                && item.FolderId != targetFolder
                && item.WorkspaceFolderId != targetFolder)
            {
                continue;
            }

            filtered.Add(item);
        }

        int skip = (pageNumber - 1) * pageSize;
        TaskRecord[] pageItems = skip >= filtered.Count
            ? []
            : filtered.Skip(skip).Take(pageSize).ToArray();
        return new PagedResult<TaskRecord>(pageItems, filtered.Count, pageNumber, pageSize);
    }

    private static string? NormalizeFilterAgentId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string trimmed = raw.Trim();
        return string.Equals(trimmed, "peony", StringComparison.OrdinalIgnoreCase)
            ? "peony-agent"
            : trimmed;
    }

    /// <summary>
    /// 更改对话标题，不改变对话的排序。
    /// </summary>
    /// <param name="id">任务标识。</param>
    /// <param name="title">去掉首尾空白后应有 1 至 120 个字符。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>更新结果，或标题无效及任务缺失信息。</returns>
    public async Task<OperationResult<bool>> RenameAsync(Guid id, string? title, CancellationToken cancellationToken = default)
    {
        string? normalized = title?.Trim();
        if (normalized is null or { Length: 0 or > MaxTitleLength })
        {
            return new(false, PeonyErrors.InvalidTaskTitle);
        }

        bool updated = await tasks.RenameTaskAsync(id, normalized, cancellationToken).ConfigureAwait(false);
        return new(updated, IsMissing: !updated);
    }

    /// <summary>
    /// 将对话移到置顶队列最前或取消置顶。
    /// </summary>
    /// <param name="id">任务标识。</param>
    /// <param name="pinned">是否置顶。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>更新结果，或任务缺失信息。</returns>
    public async Task<OperationResult<bool>> SetPinnedAsync(Guid id, bool pinned, CancellationToken cancellationToken = default)
    {
        bool updated = await tasks.SetTaskPinnedAsync(id, pinned, cancellationToken).ConfigureAwait(false);
        return new(updated, IsMissing: !updated);
    }

    /// <summary>
    /// 删除已停止的本地对话，不访问工作目录。
    /// </summary>
    /// <param name="id">任务标识。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>删除结果，或对话正在执行及任务缺失信息。</returns>
    public async Task<OperationResult<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return new(false, IsMissing: true);
        }

        if (coordinator.IsRunning(id) || task.Status is "running" or "approval" or "queued")
        {
            return new(false, PeonyErrors.TaskDeleteUnavailable);
        }

        bool deleted = await tasks.DeleteTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (deleted)
        {
            coordinator.CloseSubscriptions(id);
        }

        return new(deleted, IsMissing: !deleted);
    }

    /// <inheritdoc cref="ITaskRepository.GetTaskAsync" />
    public async Task<TaskRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return null;
        }

        IReadOnlyList<TaskEventRecord> history = await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
        TaskConversationSnapshot snapshot = TaskConversationSnapshot.Project(history, task.FolderId);
        return task with
        {
            WorkspaceFolderId = snapshot.HasWorkspaceSelection ? snapshot.SelectedWorkspaceFolderId : task.FolderId,
            HasWorkspaceHistory = task.HasWorkspaceHistory || snapshot.HasWorkspaceHistory,
        };
    }

    /// <summary>
    /// 保存下一条消息的工作文件夹，不改变正在运行的回复。
    /// </summary>
    /// <param name="id">任务标识。</param>
    /// <param name="folderId">明确选择的文件夹标识；为空时不使用文件夹。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的任务，或任务、目录缺失及不支持的结果。</returns>
    public async Task<OperationResult<TaskRecord>> SetWorkspaceAsync(Guid id, Guid? folderId, CancellationToken cancellationToken = default)
    {
        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskRecord? task = await this.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return new(null, IsMissing: true);
        }

        if (folderId is null)
        {
            (IAgentAdapter? adapter, _, _) = await agentResolver.ResolveAsync(task.AgentId, cancellationToken).ConfigureAwait(false);
            if (adapter is not ITextChatAgentAdapter || !adapter.Descriptor.Capabilities.SupportsFolderlessChat)
            {
                return new(null, PeonyErrors.TaskWorkspaceRequired);
            }
        }

        if (folderId is Guid requestedFolder && await folders.GetFolderAsync(requestedFolder, cancellationToken).ConfigureAwait(false) is null)
        {
            return new(null, PeonyErrors.FolderNotFound, true);
        }

        await coordinator.PublishEventAsync(id, TaskEventTypes.WorkspaceChanged, JsonSerializer.Serialize(folderId), cancellationToken).ConfigureAwait(false);
        return new(task with { WorkspaceFolderId = folderId });
    }

    /// <summary>
    /// 创建任务并在后台启动执行。
    /// </summary>
    /// <param name="folderId">目录标识；为空时创建纯文本对话。</param>
    /// <param name="prompt">任务需求。</param>
    /// <param name="agentId">智能体标识；为空或仅含空白时使用 Peony Agent。</param>
    /// <param name="executionMode">协作模式。</param>
    /// <param name="modelProviderId">模型提供方标识；为 <see langword="null"/> 时使用智能体的默认设置。</param>
    /// <param name="modelId">模型标识；为 <see langword="null"/> 时使用智能体的默认设置。</param>
    /// <param name="contextFiles">附加给智能体的上下文文件；为 <see langword="null"/> 时不附加文件。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>已创建的任务，不代表执行成功；找不到目录记录时返回缺失信息，不创建任务。</returns>
    /// <remarks>先保存任务，再准备执行。准备失败时，已保存的任务不会撤销。</remarks>
    public Task<OperationResult<TaskRecord>> CreateAsync(
        Guid? folderId, string prompt, string? agentId, AgentExecutionMode executionMode,
        string? modelProviderId, string? modelId, IReadOnlyList<string>? contextFiles, CancellationToken cancellationToken = default) =>
        this.CreateAsync(folderId, prompt, agentId, executionMode, modelProviderId, modelId, contextFiles, null, null, cancellationToken);

    /// <summary>
    /// 创建任务并在后台启动执行，可选指定本轮推理深度。
    /// </summary>
    /// <param name="folderId">目录标识；为空时创建纯文本对话。</param>
    /// <param name="prompt">任务需求。</param>
    /// <param name="agentId">智能体标识；为空或仅含空白时使用 Peony Agent。</param>
    /// <param name="executionMode">协作模式。</param>
    /// <param name="modelProviderId">模型提供方标识；为 <see langword="null"/> 时使用智能体的默认设置。</param>
    /// <param name="modelId">模型标识；为 <see langword="null"/> 时使用智能体的默认设置。</param>
    /// <param name="contextFiles">附加给智能体的上下文文件；为 <see langword="null"/> 时不附加文件。</param>
    /// <param name="reasoningEffort">可选的推理深度；为空时使用模型或运行时的默认设置。</param>
    /// <param name="roleModels">可选的按角色分配模型映射（如轻量辅助模型、子任务模型）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>已创建的任务，不代表执行成功；找不到目录记录时返回缺失信息，不创建任务。</returns>
    /// <remarks>先保存任务，再准备执行。准备失败时，已保存的任务不会撤销。</remarks>
    public async Task<OperationResult<TaskRecord>> CreateAsync(
        Guid? folderId, string prompt, string? agentId, AgentExecutionMode executionMode,
        string? modelProviderId, string? modelId, IReadOnlyList<string>? contextFiles,
        AgentReasoningEffort? reasoningEffort,
        IReadOnlyDictionary<string, AgentModelTarget>? roleModels = null,
        CancellationToken cancellationToken = default)
    {
        FolderInfo? folder = folderId is Guid requestedFolderId
            ? await folders.GetFolderAsync(requestedFolderId, cancellationToken).ConfigureAwait(false)
            : null;
        if (folderId is not null && folder is null)
        {
            return new(null, PeonyErrors.FolderNotFound, true);
        }

        string selectedAgentId = string.IsNullOrWhiteSpace(agentId) ? "peony-agent" : agentId.Trim();
        string title = prompt.Length > 32 ? prompt[..32] : prompt;
        if (folder is null)
        {
            (IAgentAdapter? textAdapter, string? providerId, string? defaultTextModelId) = await agentResolver.ResolveAsync(selectedAgentId, cancellationToken).ConfigureAwait(false);
            if (textAdapter is not ITextChatAgentAdapter textChat
                || !textAdapter.Descriptor.Capabilities.SupportsFolderlessChat
                || !SupportsTextChat(executionMode, contextFiles))
            {
                return new(null, PeonyErrors.TaskWorkspaceRequired);
            }

            TaskRecord chat = await tasks.CreateTaskAsync(null, title.Trim(), selectedAgentId, executionMode, "running", cancellationToken).ConfigureAwait(false);
            coordinator.StartTextChat(chat.Id, selectedAgentId, prompt, textChat, modelProviderId ?? providerId, modelId ?? defaultTextModelId, reasoningEffort);
            return new(chat);
        }

        TaskRecord task = await tasks.CreateTaskAsync(folder.Id, title.Trim(), selectedAgentId, executionMode, "running", cancellationToken).ConfigureAwait(false);
        IReadOnlyList<UserProfile> profiles = await profileRepository.ListProfilesAsync(cancellationToken).ConfigureAwait(false);
        UserProfile? activeProfile = profiles.FirstOrDefault(static p => p.IsActive) ?? profiles.FirstOrDefault();
        string? profileContext = activeProfile is null
            ? null
            : $"{activeProfile.Name} ({activeProfile.Role}, tone={activeProfile.Tone}): {activeProfile.Bio}";
        (IAgentAdapter? adapter, string? defaultProviderId, string? defaultModelId) = await agentResolver.ResolveAsync(selectedAgentId, cancellationToken).ConfigureAwait(false);
        AgentRunRequest runRequest = new(
            task.Id, folder.Path, prompt, executionMode,
            modelProviderId ?? defaultProviderId, modelId ?? defaultModelId,
            profileContext, null, contextFiles)
        {
            CanApproveMcpCalls = true,
            ReasoningEffort = reasoningEffort,
            RoleModels = roleModels,
        };
        coordinator.StartWorkspaceConversation(runRequest, adapter, selectedAgentId, folder.Id);
        return new(task);
    }

    /// <summary>
    /// 在已有对话中继续发送新消息。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="prompt">用户输入的新消息。</param>
    /// <param name="contextFiles">需要附带给智能体的文件列表。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>继续执行后的任务信息，或任务不存在等失败原因。</returns>
    public Task<OperationResult<TaskRecord>> SendMessageAsync(Guid id, string prompt, IReadOnlyList<string>? contextFiles, CancellationToken cancellationToken = default) =>
        this.SendMessageAsync(id, prompt, contextFiles, false, null, null, null, null, null, cancellationToken);

    /// <summary>
    /// 仅在目录仍与发送方选择一致时，继续任务会话。
    /// </summary>
    /// <param name="id">任务标识。</param>
    /// <param name="prompt">新需求。</param>
    /// <param name="contextFiles">上下文文件。</param>
    /// <param name="checkWorkspace">发送方是否明确指定了期望目录。</param>
    /// <param name="expectedFolderId">发送方的目录选择；为空时表示不使用目录。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>任务或目录冲突、缺失等错误。</returns>
    public Task<OperationResult<TaskRecord>> SendMessageAsync(Guid id, string prompt, IReadOnlyList<string>? contextFiles,
        bool checkWorkspace, Guid? expectedFolderId, CancellationToken cancellationToken = default) =>
        this.SendMessageAsync(id, prompt, contextFiles, checkWorkspace, expectedFolderId, null, null, null, null, cancellationToken);

    /// <summary>
    /// 仅在目录仍与发送方选择一致时，按指定模型继续任务会话。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="prompt">用户输入的新消息。</param>
    /// <param name="contextFiles">附加给智能体的文件列表。</param>
    /// <param name="checkWorkspace">是否核对发送方期望的工作文件夹。</param>
    /// <param name="expectedFolderId">发送方期望的文件夹编号；为空表示不使用文件夹。</param>
    /// <param name="modelProviderId">本次对话选用的模型提供方编号；为空时回退使用智能体默认设置。</param>
    /// <param name="modelId">本次对话选用的模型名称；为空时回退使用默认模型。</param>
    /// <param name="reasoningEffort">可选的推理深度；为空时使用模型或运行时的默认设置。</param>
    /// <param name="roleModels">可选的按角色分配模型映射（如轻量辅助模型、子任务模型）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>继续执行后的任务信息，或目录冲突、任务缺失等错误。</returns>
    public async Task<OperationResult<TaskRecord>> SendMessageAsync(Guid id, string prompt, IReadOnlyList<string>? contextFiles,
        bool checkWorkspace, Guid? expectedFolderId, string? modelProviderId, string? modelId,
        AgentReasoningEffort? reasoningEffort = null,
        IReadOnlyDictionary<string, AgentModelTarget>? roleModels = null,
        CancellationToken cancellationToken = default)
    {
        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskRecord? task = await this.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return new(null, IsMissing: true);
        }

        if (checkWorkspace && task.WorkspaceFolderId != expectedFolderId)
        {
            return new(null, PeonyErrors.TaskWorkspaceChanged);
        }

        if (task.WorkspaceFolderId is not Guid folderId)
        {
            (IAgentAdapter? textAdapter, string? providerId, string? textModelId) = await agentResolver.ResolveAsync(task.AgentId, cancellationToken).ConfigureAwait(false);
            if (textAdapter is not ITextChatAgentAdapter textChat
                || !textAdapter.Descriptor.Capabilities.SupportsFolderlessChat
                || !SupportsTextChat(AgentExecutionMode.PlanOnly, contextFiles))
            {
                return new(null, PeonyErrors.TaskWorkspaceRequired);
            }

            return coordinator.StartTextChat(id, task.AgentId, prompt, textChat, modelProviderId ?? providerId, modelId ?? textModelId, reasoningEffort)
                ? new(task)
                : new(null, PeonyErrors.TaskReplyUnavailable);
        }

        FolderInfo? folder = await folders.GetFolderAsync(folderId, cancellationToken).ConfigureAwait(false);
        if (folder is null)
        {
            return new(null, PeonyErrors.FolderNotFound, true);
        }

        (IAgentAdapter? adapter, string? defaultProviderId, string? defaultModelId) = await agentResolver.ResolveAsync(task.AgentId, cancellationToken).ConfigureAwait(false);
        AgentRunRequest runRequest = new(task.Id, folder.Path, prompt, task.ExecutionMode,
            ModelProviderId: modelProviderId ?? defaultProviderId, ModelId: modelId ?? defaultModelId,
            ContextFiles: contextFiles)
        {
            CanApproveMcpCalls = true,
            ReasoningEffort = reasoningEffort,
            RoleModels = roleModels,
        };
        return coordinator.StartWorkspaceConversation(runRequest, adapter, task.AgentId, folder.Id, task.FolderId)
            ? new(task with { HasWorkspaceHistory = true })
            : new(null, PeonyErrors.TaskReplyUnavailable);
    }

    private static bool SupportsTextChat(AgentExecutionMode mode, IReadOnlyList<string>? contextFiles) =>
        mode is AgentExecutionMode.PlanOnly or AgentExecutionMode.AskBeforeEdit && contextFiles is null or { Count: 0 };

    /// <summary>
    /// 为当前任务的最新一条提问生成一份独立的备选文本回复，不覆盖原回复也不调用任何工具。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="replySeq">要重新生成的回复完成事件序号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>成功接受请求返回任务信息，否则返回回复不存在、不支持或运行冲突原因。</returns>
    public async Task<OperationResult<TaskRecord>> RegenerateReplyAsync(Guid id, long replySeq, CancellationToken cancellationToken = default)
    {
        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return new(null, IsMissing: true);
        }

        TaskConversationSnapshot history = TaskConversationSnapshot.Project(
            await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false),
            task.FolderId);
        if (!history.ReplyQuestions.TryGetValue(replySeq, out long questionSeq))
        {
            return new(null, IsMissing: true);
        }

        if (questionSeq == 0 || questionSeq != history.LatestQuestionSeq || history.LatestOriginalReplySeq is null)
        {
            return new(null, PeonyErrors.TaskReplyUnavailable);
        }

        (IAgentAdapter? adapter, string? providerId, string? modelId) = await agentResolver.ResolveAsync(task.AgentId, cancellationToken).ConfigureAwait(false);
        if (adapter is not ITextChatAgentAdapter textChat || !adapter.Descriptor.Capabilities.SupportsReplyRegeneration)
        {
            return new(null, PeonyErrors.TaskReplyUnavailable);
        }

        history.Conversation.RemoveAt(history.Conversation.Count - 1);
        return await coordinator.TryStartRegenerationAsync(id, history, textChat, providerId, modelId, cancellationToken).ConfigureAwait(false)
            ? new(task)
            : new(null, PeonyErrors.TaskReplyUnavailable);
    }

    /// <summary>
    /// 保存或清除用户对某条已完成文本回复的本地点赞/点踩反馈。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="replySeq">回复完成事件的序号。</param>
    /// <param name="feedback">反馈值（<c>like</c>、<c>dislike</c> 或 <c>none</c>）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存结果，或者反馈无效及回复不存在的原因。</returns>
    public async Task<OperationResult<bool>> SetReplyFeedbackAsync(Guid id, long replySeq, string? feedback, CancellationToken cancellationToken = default)
    {
        if (feedback is not ("like" or "dislike" or "none"))
        {
            return new(false, PeonyErrors.InvalidTaskReplyFeedback);
        }

        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskConversationSnapshot history = TaskConversationSnapshot.Project(
            await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false));
        if (!history.ReplyQuestions.ContainsKey(replySeq))
        {
            return new(false, IsMissing: true);
        }

        string payload = JsonSerializer.Serialize(new { replySeq, feedback }, JsonDefaults.Web);
        await coordinator.PublishEventAsync(id, TaskEventTypes.FeedbackChanged, payload, cancellationToken).ConfigureAwait(false);
        return new(true);
    }

    /// <summary>
    /// 取消正在运行中的对话任务。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <returns>成功发出取消请求返回 <see langword="true"/>，任务未在运行则返回 <see langword="false"/>。</returns>
    public bool Cancel(Guid id) => coordinator.Cancel(id);

    /// <inheritdoc cref="TaskExecutionCoordinator.SubscribeAsync" />
    public IAsyncEnumerable<TaskEventRecord> SubscribeAsync(Guid id, long afterSeq, CancellationToken cancellationToken = default) =>
        coordinator.SubscribeAsync(id, afterSeq, cancellationToken);

    /// <inheritdoc cref="IFileChangeRepository.ListFileChangesAsync" />
    public Task<IReadOnlyList<FileChangeRecord>> ListChangesAsync(Guid id, CancellationToken cancellationToken = default) =>
        changes.ListFileChangesAsync(id, cancellationToken);

    /// <summary>
    /// 从已保存的任务记录中提取所有生成的成果文件列表。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>成果文件列表；任务不存在时返回 <see langword="null"/>。</returns>
    public Task<IReadOnlyList<ArtifactInfo>?> ListArtifactsAsync(Guid id, CancellationToken cancellationToken = default) =>
        this._artifactReader.ListAsync(id, cancellationToken);

    /// <summary>
    /// 在任务关联的文件夹中查找成果文件，并按需读取预览内容。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="artifactId">成果文件编号。</param>
    /// <param name="preview">是否读取预览内容；为 <see langword="false"/> 时只返回校验通过的文件路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>文件路径与预览内容；文件不存在、路径越界或读取失败时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 为了防止越界访问，不会跟随文件夹内的符号链接。应用内只预览不超过 128 KiB 的 Markdown、纯文本和 CSV 文件，其他格式只返回路径交给系统默认应用打开。
    /// CSV 最多预览 100 行；如果某行格式异常无法解析，则直接返回原始文本。
    /// </remarks>
    public Task<TaskArtifactContent?> GetArtifactContentAsync(Guid id, string artifactId, bool preview, CancellationToken cancellationToken = default) =>
        this._artifactReader.GetContentAsync(id, artifactId, preview, cancellationToken);

    /// <summary>
    /// 恢复任务执行期间产生的文件改动，将文件还原到修改或删除前的备份内容。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="changeId">要恢复的单条改动编号；为 <see langword="null"/> 时一键恢复该任务下的全部未还原改动。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>实际恢复的文件数量，或任务、文件夹缺失等失败原因。</returns>
    public Task<OperationResult<int>> RestoreAsync(Guid id, Guid? changeId, CancellationToken cancellationToken = default) =>
        this._fileRestorer.RestoreAsync(id, changeId, cancellationToken);
}
