// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 统一的任务事件投影器：只需遍历一次任务事件历史，就能还原出对话文本、当前目录选择、成果归属、文件改动归属以及回复索引。
/// </summary>
internal sealed class TaskConversationSnapshot
{
    /// <summary>
    /// 获取最新一条用户提问的事件序号。
    /// </summary>
    internal long LatestQuestionSeq { get; private set; }

    /// <summary>
    /// 获取最新一条提问对应的原始回复完成事件序号；尚未完成时为 <see langword="null"/>。
    /// </summary>
    internal long? LatestOriginalReplySeq { get; private set; }

    /// <summary>
    /// 获取最后一条非元数据事件的序号，用于检测重新生成前是否有新消息插入。
    /// </summary>
    internal long LastExecutionSeq { get; private set; }

    /// <summary>
    /// 获取是否曾显式切换或清除过工作文件夹。
    /// </summary>
    internal bool HasWorkspaceSelection { get; private set; }

    /// <summary>
    /// 获取最近一次显式选择的工作文件夹编号；显式清除目录时为 <see langword="null"/>。
    /// </summary>
    internal Guid? SelectedWorkspaceFolderId { get; private set; }

    /// <summary>
    /// 获取历史消息中是否有任一轮在绑定文件夹下执行过。
    /// </summary>
    internal bool HasWorkspaceHistory { get; private set; }

    /// <summary>
    /// 获取「已完成回复序号 -> 所属提问序号」的映射表（含原始回复与重新生成的备选回复）。
    /// </summary>
    internal Dictionary<long, long> ReplyQuestions { get; } = [];

    /// <summary>
    /// 获取按时间顺序整理好的原始对话消息列表（不包含备选回复与反馈元数据）。
    /// </summary>
    internal List<ChatMessage> Conversation { get; } = [];

    /// <summary>
    /// 获取任务期间产出的全部成果文件及其产生时所属的文件夹编号。
    /// </summary>
    internal List<(ArtifactInfo Artifact, Guid? FolderId)> Artifacts { get; } = [];

    /// <summary>
    /// 获取每条文件改动记录归属的工作文件夹编号。
    /// </summary>
    internal Dictionary<Guid, Guid> FileChangeFolders { get; } = [];

    /// <summary>
    /// 将任务事件历史投影为单一内存快照。
    /// </summary>
    /// <param name="events">按序号升序排列的任务事件列表。</param>
    /// <param name="initialFolderId">任务创建时绑定的初始文件夹编号；纯文本开聊任务为 <see langword="null"/>。</param>
    /// <returns>投影后的对话与归属快照。</returns>
    internal static TaskConversationSnapshot Project(IReadOnlyList<TaskEventRecord> events, Guid? initialFolderId = null)
    {
        TaskConversationSnapshot snapshot = new();
        StringBuilder text = new();
        long? regeneratedQuestion = null;
        Guid? activeRunFolderId = initialFolderId;

        foreach (TaskEventRecord record in events)
        {
            if (record.EventType == TaskEventTypes.WorkspaceChanged)
            {
                snapshot.HasWorkspaceSelection = true;
                snapshot.SelectedWorkspaceFolderId = JsonSerializer.Deserialize<Guid?>(record.PayloadJson);
                continue;
            }

            if (record.EventType == TaskEventTypes.FileChangeWorkspace)
            {
                using JsonDocument payload = JsonDocument.Parse(record.PayloadJson);
                Guid changeId = payload.RootElement.GetProperty("changeId").GetGuid();
                Guid folderId = payload.RootElement.GetProperty("folderId").GetGuid();
                snapshot.FileChangeFolders[changeId] = folderId;
                continue;
            }

            if (record.EventType == TaskEventTypes.FeedbackChanged)
            {
                continue;
            }

            snapshot.LastExecutionSeq = record.Seq;
            switch (record.EventType)
            {
                case TaskEventTypes.UserMessage:
                    regeneratedQuestion = null;
                    text.Clear();
                    snapshot.LatestQuestionSeq = record.Seq;
                    snapshot.LatestOriginalReplySeq = null;
                    Guid? runFolderId = ReadRunFolderId(record);
                    if (runFolderId is not null)
                    {
                        snapshot.HasWorkspaceHistory = true;
                    }

                    activeRunFolderId = runFolderId ?? initialFolderId;
                    snapshot.Conversation.Add(new(ChatRole.User, ReadString(record, "content")));
                    break;
                case TaskEventTypes.RegenerationStarted:
                    using (JsonDocument payload = JsonDocument.Parse(record.PayloadJson))
                    {
                        regeneratedQuestion = payload.RootElement.GetProperty("questionSeq").GetInt64();
                    }

                    text.Clear();
                    break;
                case nameof(TextDeltaEvent):
                    text.Append(ReadString(record, "delta"));
                    break;
                case nameof(ArtifactProducedEvent):
                    if (JsonSerializer.Deserialize<AgentRunEvent>(record.PayloadJson, JsonDefaults.Web) is ArtifactProducedEvent produced)
                    {
                        snapshot.Artifacts.Add((produced.Artifact, activeRunFolderId));
                    }

                    break;
                case nameof(RunCompletedEvent):
                    string reply = text.ToString();
                    if (!string.IsNullOrWhiteSpace(reply))
                    {
                        snapshot.ReplyQuestions.Add(record.Seq, regeneratedQuestion ?? snapshot.LatestQuestionSeq);
                        if (regeneratedQuestion is null)
                        {
                            snapshot.LatestOriginalReplySeq = record.Seq;
                            snapshot.Conversation.Add(new(ChatRole.Assistant, reply));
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

        return snapshot;
    }

    /// <summary>
    /// 从单条用户消息事件中读取该轮绑定的工作文件夹编号。
    /// </summary>
    /// <param name="record">任务事件记录。</param>
    /// <returns>该轮绑定的文件夹编号；非用户消息或未绑定文件夹时返回 <see langword="null"/>。</returns>
    internal static Guid? ReadRunFolderId(TaskEventRecord record)
    {
        if (record.EventType != TaskEventTypes.UserMessage)
        {
            return null;
        }

        using JsonDocument payload = JsonDocument.Parse(record.PayloadJson);
        return payload.RootElement.TryGetProperty("workspaceFolderId", out JsonElement folder) && folder.ValueKind == JsonValueKind.String
            ? folder.GetGuid()
            : null;
    }

    /// <summary>
    /// 判断在当前目录继续对话时，能否安全复用外部智能体上一次绑定的原生会话。
    /// </summary>
    /// <param name="records">包含当前刚写入的用户消息在内的完整事件历史。</param>
    /// <param name="folderId">本轮选择的工作文件夹编号。</param>
    /// <param name="originalFolderId">任务创建时的初始文件夹编号。</param>
    /// <returns>可复用的原生会话编号（切换目录或不匹配时为 <see langword="null"/>），以及本轮是否发生了目录切换。</returns>
    internal static (string? SessionId, bool ChangedWorkspace) ReadWorkspaceSession(
        IReadOnlyList<TaskEventRecord> records,
        Guid folderId,
        Guid? originalFolderId)
    {
        Guid? previousFolderId = originalFolderId;
        Guid? boundFolderId = null;
        string? boundSessionId = null;
        int currentMessage = records.Count - 1;
        while (currentMessage >= 0 && records[currentMessage].EventType != TaskEventTypes.UserMessage)
        {
            currentMessage--;
        }

        for (int index = 0; index < currentMessage; index++)
        {
            TaskEventRecord record = records[index];
            if (record.EventType == TaskEventTypes.UserMessage)
            {
                previousFolderId = ReadRunFolderId(record) ?? originalFolderId;
            }
            else if (record.EventType == nameof(SessionBoundEvent))
            {
                using JsonDocument payload = JsonDocument.Parse(record.PayloadJson);
                if (payload.RootElement.TryGetProperty("externalSessionId", out JsonElement session))
                {
                    boundSessionId = session.GetString();
                    boundFolderId = previousFolderId;
                }
            }
        }

        bool changedWorkspace = folderId != previousFolderId;
        return (!changedWorkspace && folderId == boundFolderId ? boundSessionId : null, changedWorkspace);
    }

    private static string ReadString(TaskEventRecord record, string propertyName)
    {
        using JsonDocument payload = JsonDocument.Parse(record.PayloadJson);
        return payload.RootElement.ValueKind == JsonValueKind.Object
            && payload.RootElement.TryGetProperty(propertyName, out JsonElement value)
            && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }
}
