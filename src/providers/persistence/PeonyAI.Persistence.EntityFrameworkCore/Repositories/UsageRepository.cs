// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

/// <summary>基于 EF Core 读写 Token 用量投影表并提供多维度汇总查询。</summary>
/// <param name="dbContextFactory">创建独立数据库上下文的工厂。</param>
internal sealed class UsageRepository(IPeonyAIDbContextFactory dbContextFactory) : IUsageRepository
{
    /// <inheritdoc />
    public async Task RecordAsync(UsageRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        await using PeonyAIDbContext context = dbContextFactory.Build();
        context.Add(new UsageRecordEntity
        {
            Id = record.Id,
            TaskId = record.TaskId,
            AgentId = record.AgentId,
            ModelId = record.ModelId,
            InputTokens = record.InputTokens,
            OutputTokens = record.OutputTokens,
            CachedInputTokens = record.CachedInputTokens,
            TotalTokens = record.TotalTokens,
            DurationMilliseconds = record.DurationMilliseconds,
            RecordedAt = record.RecordedAt.ToUniversalTime(),
        });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<UsageSummary> GetSummaryAsync(int? days = null, CancellationToken cancellationToken = default) =>
        this.GetSummaryAsync(days, from: null, toExclusive: null, cancellationToken);

    /// <inheritdoc />
    public async Task<UsageSummary> GetSummaryAsync(
        int? days,
        DateTimeOffset? from,
        DateTimeOffset? toExclusive,
        CancellationToken cancellationToken = default)
    {
        bool hasCustomRange = from is not null || toExclusive is not null;
        int? normalizedDays = !hasCustomRange && days is > 0 ? Math.Min(days.Value, 3650) : null;
        DateTimeOffset? lowerBound = hasCustomRange
            ? from?.ToUniversalTime()
            : normalizedDays is { } d
                ? new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-(d - 1)), TimeSpan.Zero)
                : null;
        DateTimeOffset? upperBound = hasCustomRange ? toExclusive?.ToUniversalTime() : null;

        await using PeonyAIDbContext context = dbContextFactory.Build();
        IQueryable<UsageRecordEntity> query = context.UsageRecords.AsNoTracking();
        if (lowerBound is { } since)
        {
            query = query.Where(row => row.RecordedAt >= since);
        }

        if (upperBound is { } until)
        {
            query = query.Where(row => row.RecordedAt < until);
        }

        List<UsageRecordEntity> rows = await query.ToListAsync(cancellationToken).ConfigureAwait(false);

        int runCount = rows.Count;
        int reportedRunCount = 0;
        long totalInput = 0;
        long totalOutput = 0;
        long totalCached = 0;
        long totalTokens = 0;

        Dictionary<string, Bucket> byAgent = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Bucket> byModel = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, DailyBucket> byDay = new(StringComparer.Ordinal);

        foreach (UsageRecordEntity row in rows)
        {
            long rowInput = row.InputTokens ?? 0;
            long rowOutput = row.OutputTokens ?? 0;
            long rowCached = row.CachedInputTokens ?? 0;
            long rowTotal = row.TotalTokens ?? (row.InputTokens is not null && row.OutputTokens is not null ? rowInput + rowOutput : 0);
            bool reported = row.TotalTokens is not null || row.InputTokens is not null || row.OutputTokens is not null;

            if (reported)
            {
                reportedRunCount++;
                totalInput += rowInput;
                totalOutput += rowOutput;
                totalCached += rowCached;
                totalTokens += rowTotal;
            }

            Accumulate(byAgent, string.IsNullOrWhiteSpace(row.AgentId) ? "unknown" : row.AgentId, reported, rowInput, rowOutput, rowCached, rowTotal);
            Accumulate(byModel, string.IsNullOrWhiteSpace(row.ModelId) ? "(default)" : row.ModelId, reported, rowInput, rowOutput, rowCached, rowTotal);

            string dayKey = row.RecordedAt.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (!byDay.TryGetValue(dayKey, out DailyBucket? dayBucket))
            {
                dayBucket = new DailyBucket();
                byDay[dayKey] = dayBucket;
            }

            dayBucket.RunCount++;
            if (reported)
            {
                dayBucket.TotalTokens += rowTotal;
            }
        }

        IReadOnlyList<UsageBreakdownItem> agentItems = [.. byAgent
            .Select(static kv => new UsageBreakdownItem(kv.Key, kv.Value.RunCount, kv.Value.ReportedRunCount, kv.Value.InputTokens, kv.Value.OutputTokens, kv.Value.CachedInputTokens, kv.Value.TotalTokens))
            .OrderByDescending(static item => item.TotalTokens)
            .ThenByDescending(static item => item.RunCount)
            .ThenBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)];

        IReadOnlyList<UsageBreakdownItem> modelItems = [.. byModel
            .Select(static kv => new UsageBreakdownItem(kv.Key, kv.Value.RunCount, kv.Value.ReportedRunCount, kv.Value.InputTokens, kv.Value.OutputTokens, kv.Value.CachedInputTokens, kv.Value.TotalTokens))
            .OrderByDescending(static item => item.TotalTokens)
            .ThenByDescending(static item => item.RunCount)
            .ThenBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)];

        IReadOnlyList<UsageDailyPoint> dailyPoints = [.. byDay
            .OrderBy(static kv => kv.Key, StringComparer.Ordinal)
            .Select(static kv => new UsageDailyPoint(kv.Key, kv.Value.RunCount, kv.Value.TotalTokens))];

        return new UsageSummary(
            normalizedDays,
            runCount,
            reportedRunCount,
            totalInput,
            totalOutput,
            totalCached,
            totalTokens,
            agentItems,
            modelItems,
            dailyPoints);
    }

    private static void Accumulate(
        Dictionary<string, Bucket> map,
        string key,
        bool reported,
        long input,
        long output,
        long cached,
        long total)
    {
        if (!map.TryGetValue(key, out Bucket? bucket))
        {
            bucket = new Bucket();
            map[key] = bucket;
        }

        bucket.RunCount++;
        if (reported)
        {
            bucket.ReportedRunCount++;
            bucket.InputTokens += input;
            bucket.OutputTokens += output;
            bucket.CachedInputTokens += cached;
            bucket.TotalTokens += total;
        }
    }

    private sealed class Bucket
    {
        public int RunCount { get; set; }

        public int ReportedRunCount { get; set; }

        public long InputTokens { get; set; }

        public long OutputTokens { get; set; }

        public long CachedInputTokens { get; set; }

        public long TotalTokens { get; set; }
    }

    private sealed class DailyBucket
    {
        public int RunCount { get; set; }

        public long TotalTokens { get; set; }
    }
}
