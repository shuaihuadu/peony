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
    internal const string WorkspaceChanged = "TaskWorkspaceChangedEvent";
    internal const string FileChangeWorkspace = "FileChangeWorkspaceEvent";
    private const int MaxTitleLength = 120;

    internal static bool IsWorkspaceMetadata(TaskEventRecord record) => record.EventType is WorkspaceChanged or FileChangeWorkspace;

    /// <inheritdoc cref="ITaskRepository.ListTasksAsync" />
    public Task<IReadOnlyList<TaskRecord>> ListAsync(CancellationToken cancellationToken = default) =>
        tasks.ListTasksAsync(cancellationToken);

    /// <inheritdoc cref="ITaskRepository.ListTaskPageAsync" />
    public Task<PagedResult<TaskRecord>> ListPageAsync(int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        tasks.ListTaskPageAsync(pageNumber, pageSize, cancellationToken);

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
        TaskEventRecord? selection = history.LastOrDefault(static item => item.EventType == WorkspaceChanged);
        return task with
        {
            WorkspaceFolderId = selection is null ? task.FolderId : JsonSerializer.Deserialize<Guid?>(selection.PayloadJson),
            HasWorkspaceHistory = task.HasWorkspaceHistory || history.Any(static item => ReadRunFolderId(item) is not null),
        };
    }

    internal static Guid? ReadRunFolderId(TaskEventRecord record)
    {
        if (record.EventType != "UserMessageEvent")
        {
            return null;
        }

        using JsonDocument payload = JsonDocument.Parse(record.PayloadJson);
        return payload.RootElement.TryGetProperty("workspaceFolderId", out JsonElement folder) && folder.ValueKind == JsonValueKind.String
            ? folder.GetGuid()
            : null;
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
            if (adapter is not PeonyAgentAdapter)
            {
                return new(null, PeonyErrors.TaskWorkspaceRequired);
            }
        }

        if (folderId is Guid requestedFolder && await folders.GetFolderAsync(requestedFolder, cancellationToken).ConfigureAwait(false) is null)
        {
            return new(null, PeonyErrors.FolderNotFound, true);
        }

        await coordinator.PublishEventAsync(id, WorkspaceChanged, JsonSerializer.Serialize(folderId), cancellationToken).ConfigureAwait(false);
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
    public async Task<OperationResult<TaskRecord>> CreateAsync(
        Guid? folderId, string prompt, string? agentId, AgentExecutionMode executionMode,
        string? modelProviderId, string? modelId, IReadOnlyList<string>? contextFiles, CancellationToken cancellationToken = default)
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
            if (textAdapter is not PeonyAgentAdapter peony || !SupportsTextChat(executionMode, contextFiles))
            {
                return new(null, PeonyErrors.TaskWorkspaceRequired);
            }

            TaskRecord chat = await tasks.CreateTaskAsync(null, title.Trim(), selectedAgentId, executionMode, "running", cancellationToken).ConfigureAwait(false);
            coordinator.StartTextChat(chat.Id, selectedAgentId, prompt, peony, modelProviderId ?? providerId, modelId ?? defaultTextModelId);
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
        this.SendMessageAsync(id, prompt, contextFiles, false, null, cancellationToken);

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
    public async Task<OperationResult<TaskRecord>> SendMessageAsync(Guid id, string prompt, IReadOnlyList<string>? contextFiles,
        bool checkWorkspace, Guid? expectedFolderId, CancellationToken cancellationToken = default)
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
            if (textAdapter is not PeonyAgentAdapter peony || !SupportsTextChat(AgentExecutionMode.PlanOnly, contextFiles))
            {
                return new(null, PeonyErrors.TaskWorkspaceRequired);
            }

            return coordinator.StartTextChat(id, task.AgentId, prompt, peony, providerId, textModelId)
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
            ModelProviderId: defaultProviderId, ModelId: defaultModelId,
            ContextFiles: contextFiles)
        {
            CanApproveMcpCalls = true,
        };
        return coordinator.StartWorkspaceConversation(runRequest, adapter, task.AgentId, folder.Id, task.FolderId)
            ? new(task with { HasWorkspaceHistory = true })
            : new(null, PeonyErrors.TaskReplyUnavailable);
    }

    private static bool SupportsTextChat(AgentExecutionMode mode, IReadOnlyList<string>? contextFiles) =>
        mode is AgentExecutionMode.PlanOnly or AgentExecutionMode.AskBeforeEdit && contextFiles is null or { Count: 0 };

    /// <summary>为同一任务的最新问题启动独立的文本生成，不改变原会话。</summary>
    /// <param name="id">任务标识。</param>
    /// <param name="replySeq">回复完成事件的序号。</param>
    /// <param name="cancellationToken">取消请求校验的令牌；后台执行通过任务取消入口停止。</param>
    /// <returns>已接受的任务，或者回复缺失、过期、不支持或运行冲突的结果。</returns>
    public async Task<OperationResult<TaskRecord>> RegenerateReplyAsync(Guid id, long replySeq, CancellationToken cancellationToken = default)
    {
        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return new(null, IsMissing: true);
        }

        TaskReplyHistory history = TaskReplyHistory.Read(await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false));
        if (!history.ReplyQuestions.TryGetValue(replySeq, out long questionSeq))
        {
            return new(null, IsMissing: true);
        }

        if (questionSeq == 0 || questionSeq != history.LatestQuestionSeq || history.LatestOriginalReplySeq is null)
        {
            return new(null, PeonyErrors.TaskReplyUnavailable);
        }

        (IAgentAdapter? adapter, string? providerId, string? modelId) = await agentResolver.ResolveAsync(task.AgentId, cancellationToken).ConfigureAwait(false);
        if (adapter is not PeonyAgentAdapter peony)
        {
            return new(null, PeonyErrors.TaskReplyUnavailable);
        }

        history.Conversation.RemoveAt(history.Conversation.Count - 1);
        return await coordinator.TryStartRegenerationAsync(id, history, peony, providerId, modelId, cancellationToken).ConfigureAwait(false)
            ? new(task)
            : new(null, PeonyErrors.TaskReplyUnavailable);
    }

    /// <summary>保存或清除一条已完成文本回复的本机反馈。</summary>
    /// <param name="id">任务标识。</param>
    /// <param name="replySeq">回复完成事件的序号。</param>
    /// <param name="feedback">点赞、点踩或清除反馈。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存结果，或者无效反馈及回复缺失信息。</returns>
    public async Task<OperationResult<bool>> SetReplyFeedbackAsync(Guid id, long replySeq, string? feedback, CancellationToken cancellationToken = default)
    {
        if (feedback is not ("like" or "dislike" or "none"))
        {
            return new(false, PeonyErrors.InvalidTaskReplyFeedback);
        }

        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskReplyHistory history = TaskReplyHistory.Read(await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false));
        if (!history.ReplyQuestions.ContainsKey(replySeq))
        {
            return new(false, IsMissing: true);
        }

        string payload = JsonSerializer.Serialize(new { replySeq, feedback }, JsonDefaults.Web);
        await coordinator.PublishEventAsync(id, TaskReplyHistory.FeedbackChanged, payload, cancellationToken).ConfigureAwait(false);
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
    public async Task<IReadOnlyList<ArtifactInfo>?> ListArtifactsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false) is null)
        {
            return null;
        }

        IReadOnlyList<TaskEventRecord> history = await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
        return history
            .Where(record => record.EventType == nameof(ArtifactProducedEvent))
            .Select(record => JsonSerializer.Deserialize<AgentRunEvent>(record.PayloadJson, JsonDefaults.Web))
            .OfType<ArtifactProducedEvent>()
            .Select(record => record.Artifact)
            .ToArray();
    }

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
    public async Task<TaskArtifactContent?> GetArtifactContentAsync(Guid id, string artifactId, bool preview, CancellationToken cancellationToken = default)
    {
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return null;
        }

        IReadOnlyList<TaskEventRecord> history = await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
        Guid? runFolderId = task.FolderId;
        Guid? artifactFolderId = null;
        ArtifactInfo? artifact = null;
        foreach (TaskEventRecord record in history)
        {
            if (record.EventType == "UserMessageEvent")
            {
                runFolderId = ReadRunFolderId(record) ?? task.FolderId;
            }
            else if (record.EventType == nameof(ArtifactProducedEvent)
                && JsonSerializer.Deserialize<AgentRunEvent>(record.PayloadJson, JsonDefaults.Web) is ArtifactProducedEvent produced
                && produced.Artifact.Id == artifactId)
            {
                artifact = produced.Artifact;
                artifactFolderId = runFolderId;
            }
        }

        FolderInfo? folder = artifactFolderId is Guid folderId ? await folders.GetFolderAsync(folderId, cancellationToken).ConfigureAwait(false) : null;
        if (artifact is null || folder is null)
        {
            return null;
        }

        try
        {
            string path = fileGuard.ResolveSafePath(folder.Path, artifact.RelativePath);
            FileInfo file = new(path);
            if (!file.Exists)
            {
                return null;
            }

            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder.Path));
            for (FileSystemInfo? entry = file; entry is not null && entry.FullName != root;
                 entry = entry is FileInfo currentFile ? currentFile.Directory : ((DirectoryInfo)entry).Parent)
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return null;
                }
            }

            const int MaxPreviewBytes = 128 * 1024;
            string extension = file.Extension.ToLowerInvariant();
            if (!preview || file.Length > MaxPreviewBytes || extension is not (".md" or ".markdown" or ".txt" or ".csv"))
            {
                return new(path);
            }

            byte[] buffer = new byte[MaxPreviewBytes + 1];
            await using FileStream stream = File.OpenRead(path);
            int length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            if (length > MaxPreviewBytes)
            {
                return new(path);
            }

            string text = Encoding.UTF8.GetString(buffer, 0, length).TrimStart('\uFEFF');
            if (extension != ".csv")
            {
                return new(path, text);
            }

            using StringReader reader = new(text);
            using Microsoft.VisualBasic.FileIO.TextFieldParser parser = new(reader);
            parser.SetDelimiters(",");
            List<string[]> rows = [];
            try
            {
                while (!parser.EndOfData && rows.Count < 100)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    rows.Add(parser.ReadFields() ?? []);
                }
            }
            catch (Microsoft.VisualBasic.FileIO.MalformedLineException)
            {
                return new(path, text);
            }

            return new(path, Rows: rows);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// 恢复任务执行期间产生的文件改动，将文件还原到修改或删除前的备份内容。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="changeId">要恢复的单条改动编号；为 <see langword="null"/> 时一键恢复该任务下的全部未还原改动。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>实际恢复的文件数量，或任务、文件夹缺失等失败原因。</returns>
    public async Task<OperationResult<int>> RestoreAsync(Guid id, Guid? changeId, CancellationToken cancellationToken = default)
    {
        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return new(0, IsMissing: true);
        }

        IReadOnlyList<TaskEventRecord> history = await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (task.FolderId is null && !history.Any(static item => ReadRunFolderId(item) is not null))
        {
            return new(0, PeonyErrors.TaskWorkspaceRequired);
        }

        Dictionary<Guid, Guid> owners = [];
        foreach (TaskEventRecord item in history.Where(static item => item.EventType == FileChangeWorkspace))
        {
            using JsonDocument payload = JsonDocument.Parse(item.PayloadJson);
            owners.Add(payload.RootElement.GetProperty("changeId").GetGuid(), payload.RootElement.GetProperty("folderId").GetGuid());
        }

        IReadOnlyList<FileChangeRecord> records = await changes.ListFileChangesAsync(id, cancellationToken).ConfigureAwait(false);
        List<(Guid ChangeId, Guid FolderId)> targets = [];
        foreach (FileChangeRecord record in records.Reverse().Where(record => !record.Restored && (changeId is null || record.Id == changeId)))
        {
            Guid? owner = owners.TryGetValue(record.Id, out Guid folderId) ? folderId : task.FolderId;
            if (owner is not Guid targetFolderId)
            {
                return new(0, PeonyErrors.FolderNotFound, true);
            }

            targets.Add((record.Id, targetFolderId));
        }

        Dictionary<Guid, string> roots = [];
        foreach (Guid folderId in targets.Select(static target => target.FolderId).Distinct())
        {
            FolderInfo? folder = await folders.GetFolderAsync(folderId, cancellationToken).ConfigureAwait(false);
            if (folder is null)
            {
                return new(0, PeonyErrors.FolderNotFound, true);
            }

            roots.Add(folderId, folder.Path);
        }

        int restored = 0;
        foreach ((Guid targetId, Guid folderId) in targets)
        {
            restored += await fileGuard.RestoreAsync(id, roots[folderId], targetId, cancellationToken).ConfigureAwait(false);
        }

        return new(restored);
    }

    internal sealed class TaskReplyHistory
    {
        internal const string RegenerationStarted = "ReplyRegenerationStartedEvent";
        internal const string FeedbackChanged = "ReplyFeedbackChangedEvent";

        internal long LatestQuestionSeq { get; private set; }
        internal long? LatestOriginalReplySeq { get; private set; }
        internal long LastExecutionSeq { get; private set; }
        internal Dictionary<long, long> ReplyQuestions { get; } = [];
        internal List<ChatMessage> Conversation { get; } = [];

        internal static TaskReplyHistory Read(IReadOnlyList<TaskEventRecord> events)
        {
            TaskReplyHistory history = new();
            StringBuilder text = new();
            long? regeneratedQuestion = null;
            foreach (TaskEventRecord record in events)
            {
                if (record.EventType == FeedbackChanged || IsWorkspaceMetadata(record))
                {
                    continue;
                }

                history.LastExecutionSeq = record.Seq;
                switch (record.EventType)
                {
                    case "UserMessageEvent":
                        regeneratedQuestion = null;
                        text.Clear();
                        history.LatestQuestionSeq = record.Seq;
                        history.LatestOriginalReplySeq = null;
                        history.Conversation.Add(new(ChatRole.User, ReadString(record, "content")));
                        break;
                    case RegenerationStarted:
                        using (JsonDocument payload = JsonDocument.Parse(record.PayloadJson))
                        {
                            regeneratedQuestion = payload.RootElement.GetProperty("questionSeq").GetInt64();
                        }

                        text.Clear();
                        break;
                    case nameof(TextDeltaEvent):
                        text.Append(ReadString(record, "delta"));
                        break;
                    case nameof(RunCompletedEvent):
                        string reply = text.ToString();
                        if (!string.IsNullOrWhiteSpace(reply))
                        {
                            history.ReplyQuestions.Add(record.Seq, regeneratedQuestion ?? history.LatestQuestionSeq);
                            if (regeneratedQuestion is null)
                            {
                                history.LatestOriginalReplySeq = record.Seq;
                                history.Conversation.Add(new(ChatRole.Assistant, reply));
                            }
                        }

                        regeneratedQuestion = null;
                        text.Clear();
                        break;
                    case nameof(RunFailedEvent):
                        regeneratedQuestion = null;
                        text.Clear();
                        break;
                }
            }

            return history;
        }

        private static string ReadString(TaskEventRecord record, string propertyName)
        {
            using JsonDocument payload = JsonDocument.Parse(record.PayloadJson);
            return payload.RootElement.GetProperty(propertyName).GetString() ?? string.Empty;
        }
    }
}
