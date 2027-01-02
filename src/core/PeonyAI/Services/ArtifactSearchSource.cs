// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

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
