// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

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
