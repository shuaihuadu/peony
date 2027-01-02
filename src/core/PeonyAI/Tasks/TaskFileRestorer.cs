// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 负责将任务执行期间修改或删除的文件，按各自原本所属的工作文件夹从备份还原。
/// </summary>
/// <param name="tasks">任务记录存储。</param>
/// <param name="folders">已登记文件夹存储。</param>
/// <param name="events">任务事件存储。</param>
/// <param name="changes">文件改动记录存储。</param>
/// <param name="coordinator">任务并发协调器，保证恢复期间不与删除或执行冲突。</param>
/// <param name="fileGuard">执行实际文件备份还原的保护服务。</param>
internal sealed class TaskFileRestorer(
    ITaskRepository tasks,
    IFolderRepository folders,
    ITaskEventStore events,
    IFileChangeRepository changes,
    TaskExecutionCoordinator coordinator,
    IWorkspaceFileGuard fileGuard)
{
    /// <summary>
    /// 恢复指定任务中的单条或全部未还原文件改动。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="changeId">要恢复的单条改动编号；为 <see langword="null"/> 时按逆序一键恢复全部改动。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>成功恢复的文件数，或任务与文件夹缺失等失败原因。</returns>
    internal async Task<OperationResult<int>> RestoreAsync(Guid id, Guid? changeId, CancellationToken cancellationToken = default)
    {
        using TaskExecutionCoordinator.TaskMutation mutation = await coordinator.EnterMutationAsync(id, cancellationToken).ConfigureAwait(false);
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return new(0, IsMissing: true);
        }

        IReadOnlyList<TaskEventRecord> history = await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
        TaskConversationSnapshot snapshot = TaskConversationSnapshot.Project(history, task.FolderId);
        if (task.FolderId is null && !snapshot.HasWorkspaceHistory)
        {
            return new(0, PeonyErrors.TaskWorkspaceRequired);
        }

        IReadOnlyList<FileChangeRecord> records = await changes.ListFileChangesAsync(id, cancellationToken).ConfigureAwait(false);
        List<(Guid ChangeId, Guid FolderId)> targets = [];
        // 按时间倒序还原，确保同一文件被多次修改时能准确回到最初状态。
        foreach (FileChangeRecord record in records.Reverse().Where(record => !record.Restored && (changeId is null || record.Id == changeId)))
        {
            Guid? owner = snapshot.FileChangeFolders.TryGetValue(record.Id, out Guid folderId) ? folderId : task.FolderId;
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
}
