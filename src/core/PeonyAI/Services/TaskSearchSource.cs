// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 聊天会话搜索源：通过任务仓储下推筛选，按标题或智能体匹配会话。
/// </summary>
/// <param name="tasks">任务仓储。</param>
internal sealed class TaskSearchSource(ITaskRepository tasks) : IWorkspaceSearchSource
{
    /// <inheritdoc />
    public string Scope => "tasks";

    /// <inheritdoc />
    public async Task<IReadOnlyList<WorkspaceSearchHit>> SearchAsync(string? query, int limit, CancellationToken cancellationToken = default)
    {
        PagedResult<TaskRecord> page = await tasks.ListTaskPageAsync(1, limit, query, agentId: null, folderId: null, cancellationToken).ConfigureAwait(false);
        return [.. page.Items.Select(static task => new WorkspaceSearchHit(
            "task",
            task.Id.ToString(),
            task.Title,
            null,
            task.Id,
            task.AgentId,
            task.Status,
            task.UpdatedAt))];
    }
}
