// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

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
