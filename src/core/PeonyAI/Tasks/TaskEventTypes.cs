// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 集中定义任务事件流中使用的非 <see cref="AgentRunEvent"/> 内部事件类型名称，避免各处硬编码字符串。
/// </summary>
internal static class TaskEventTypes
{
    /// <summary>
    /// 用户发送的一条提问消息。
    /// </summary>
    internal const string UserMessage = "UserMessageEvent";

    /// <summary>
    /// 用户切换或清除对话工作文件夹的元数据记录。
    /// </summary>
    internal const string WorkspaceChanged = "TaskWorkspaceChangedEvent";

    /// <summary>
    /// 记录某条文件改动属于哪个工作文件夹的元数据记录。
    /// </summary>
    internal const string FileChangeWorkspace = "FileChangeWorkspaceEvent";

    /// <summary>
    /// 标记开始为最新提问生成一条独立备选文本回复。
    /// </summary>
    internal const string RegenerationStarted = "ReplyRegenerationStartedEvent";

    /// <summary>
    /// 记录用户对某条已完成回复的点赞、点踩或清除反馈。
    /// </summary>
    internal const string FeedbackChanged = "ReplyFeedbackChangedEvent";

    /// <summary>
    /// 判断指定事件是否仅用于记录工作文件夹归属，不属于对话或执行进度。
    /// </summary>
    /// <param name="record">待判断的任务事件记录。</param>
    /// <returns>是工作区元数据事件时返回 <see langword="true"/>。</returns>
    internal static bool IsWorkspaceMetadata(TaskEventRecord record) =>
        record.EventType is WorkspaceChanged or FileChangeWorkspace;

    /// <summary>
    /// 判断指定事件是否属于非执行类元数据（反馈或工作区记录），不会阻断或改变对话主线。
    /// </summary>
    /// <param name="record">待判断的任务事件记录。</param>
    /// <returns>是元数据事件时返回 <see langword="true"/>。</returns>
    internal static bool IsNonExecutionMetadata(TaskEventRecord record) =>
        record.EventType == FeedbackChanged || IsWorkspaceMetadata(record);
}
