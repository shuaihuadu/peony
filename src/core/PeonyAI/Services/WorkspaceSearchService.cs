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

/// <summary>
/// 任务产物搜索源：扫描持久化产物事件，按文件名、路径或所属任务标题检索产物。
/// </summary>
/// <param name="events">任务事件存储。</param>
/// <param name="tasks">任务仓储。</param>
internal sealed class ArtifactSearchSource(ITaskEventStore events, ITaskRepository tasks) : IWorkspaceSearchSource
{
    /// <inheritdoc />
    public string Scope => "artifacts";

    /// <inheritdoc />
    public async Task<IReadOnlyList<WorkspaceSearchHit>> SearchAsync(string? query, int limit, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<TaskEventRecord> records = await events
            .ListEventsByTypeAsync(nameof(ArtifactProducedEvent), limit: 300, cancellationToken)
            .ConfigureAwait(false);
        if (records.Count == 0)
        {
            return [];
        }

        IReadOnlyList<TaskRecord> allTasks = await tasks.ListTasksAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<Guid, TaskRecord> taskMap = allTasks.ToDictionary(static t => t.Id);

        List<WorkspaceSearchHit> hits = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        foreach (TaskEventRecord record in records)
        {
            if (!taskMap.TryGetValue(record.TaskId, out TaskRecord? task))
            {
                continue;
            }

            ArtifactInfo? artifact = TryReadArtifact(record.PayloadJson);
            if (artifact is null)
            {
                continue;
            }

            string dedupKey = $"{record.TaskId}:{artifact.RelativePath}";
            if (!seen.Add(dedupKey))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(query)
                && !artifact.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !artifact.RelativePath.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !task.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            hits.Add(new WorkspaceSearchHit(
                "artifact",
                artifact.Id,
                artifact.Label,
                $"{task.Title} · {artifact.RelativePath}",
                record.TaskId,
                task.AgentId,
                artifact.Type.ToString(),
                record.CreatedAt));

            if (hits.Count >= limit)
            {
                break;
            }
        }

        return hits;
    }

    private static ArtifactInfo? TryReadArtifact(string payloadJson)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(payloadJson);
            if (doc.RootElement.TryGetProperty("artifact", out JsonElement artifactProp)
                && artifactProp.ValueKind == JsonValueKind.Object)
            {
                return JsonSerializer.Deserialize<ArtifactInfo>(artifactProp.GetRawText(), JsonDefaults.Web);
            }
        }
        catch (JsonException)
        {
            // Ignore malformed legacy event payloads.
        }

        return null;
    }
}

/// <summary>
/// 定时任务搜索源：按计划名称、执行提示词或最近摘要检索定时任务。
/// </summary>
/// <param name="schedules">定时任务仓储。</param>
internal sealed class ScheduleSearchSource(IScheduleRepository schedules) : IWorkspaceSearchSource
{
    /// <inheritdoc />
    public string Scope => "schedules";

    /// <inheritdoc />
    public async Task<IReadOnlyList<WorkspaceSearchHit>> SearchAsync(string? query, int limit, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ScheduleDefinition> all = await schedules.ListSchedulesAsync(cancellationToken).ConfigureAwait(false);
        IEnumerable<ScheduleDefinition> matched = string.IsNullOrEmpty(query)
            ? all
            : all.Where(s =>
                s.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || s.Prompt.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrEmpty(s.LastRunSummary) && s.LastRunSummary.Contains(query, StringComparison.OrdinalIgnoreCase)));

        return [.. matched
            .OrderByDescending(static s => s.UpdatedAt)
            .Take(limit)
            .Select(static s => new WorkspaceSearchHit(
                "schedule",
                s.Id,
                s.Name,
                s.Prompt.Length > 100 ? $"{s.Prompt[..100]}…" : s.Prompt,
                null,
                s.AgentId,
                s.Enabled ? "active" : "paused",
                s.UpdatedAt))];
    }
}

/// <summary>
/// 聚合并分发全局搜索请求到各 <see cref="IWorkspaceSearchSource"/> 策略源。
/// </summary>
/// <param name="sources">已注册的搜索源集合。</param>
public sealed class WorkspaceSearchService(IEnumerable<IWorkspaceSearchSource> sources)
{
    private readonly Dictionary<string, IWorkspaceSearchSource> _sources = sources
        .GroupBy(static s => s.Scope, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(static g => g.Key, static g => g.Last(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 在指定范围内并行执行全局搜索。
    /// </summary>
    /// <param name="query">搜索关键词；为空时返回各分类最近条目。</param>
    /// <param name="scope">查询范围（<c>all</c> / <c>tasks</c> / <c>artifacts</c> / <c>schedules</c>）。</param>
    /// <param name="limit">每个分类的最大返回条数（1–50）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>聚合后的搜索响应。</returns>
    public async Task<WorkspaceSearchResponse> SearchAsync(
        string? query,
        string? scope = "all",
        int limit = 8,
        CancellationToken cancellationToken = default)
    {
        string normalizedQuery = query?.Trim() ?? string.Empty;
        string normalizedScope = string.IsNullOrWhiteSpace(scope)
            ? "all"
            : scope.Trim().ToLowerInvariant();
        int cappedLimit = Math.Clamp(limit, 1, 50);

        Task<IReadOnlyList<WorkspaceSearchHit>> tasksTask = this.RunScopeAsync("tasks", normalizedScope, normalizedQuery, cappedLimit, cancellationToken);
        Task<IReadOnlyList<WorkspaceSearchHit>> artifactsTask = this.RunScopeAsync("artifacts", normalizedScope, normalizedQuery, cappedLimit, cancellationToken);
        Task<IReadOnlyList<WorkspaceSearchHit>> schedulesTask = this.RunScopeAsync("schedules", normalizedScope, normalizedQuery, cappedLimit, cancellationToken);

        await Task.WhenAll(tasksTask, artifactsTask, schedulesTask).ConfigureAwait(false);

        return new WorkspaceSearchResponse(
            normalizedQuery,
            normalizedScope,
            await tasksTask.ConfigureAwait(false),
            await artifactsTask.ConfigureAwait(false),
            await schedulesTask.ConfigureAwait(false));
    }

    private Task<IReadOnlyList<WorkspaceSearchHit>> RunScopeAsync(
        string targetScope,
        string requestedScope,
        string query,
        int limit,
        CancellationToken cancellationToken)
    {
        if (requestedScope != "all" && !string.Equals(requestedScope, targetScope, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult<IReadOnlyList<WorkspaceSearchHit>>([]);
        }

        if (!this._sources.TryGetValue(targetScope, out IWorkspaceSearchSource? source))
        {
            return Task.FromResult<IReadOnlyList<WorkspaceSearchHit>>([]);
        }

        return source.SearchAsync(query, limit, cancellationToken);
    }
}
