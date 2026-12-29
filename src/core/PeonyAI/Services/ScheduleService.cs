// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PeonyAI;

/// <summary>
/// 管理定时计划并支持手动执行。
/// </summary>
/// <param name="store">定时任务仓储。</param>
/// <param name="executor">计划执行器。</param>
/// <param name="logger">记录计划配置变更。</param>
public sealed class ScheduleService(IScheduleRepository store, ScheduleExecutor executor, ILogger<ScheduleService> logger)
{
    /// <summary>
    /// 创建不输出运行日志的定时计划服务。
    /// </summary>
    /// <param name="store">定时任务仓储。</param>
    /// <param name="executor">计划执行器。</param>
    public ScheduleService(IScheduleRepository store, ScheduleExecutor executor)
        : this(store, executor, NullLogger<ScheduleService>.Instance)
    {
    }

    /// <inheritdoc cref="IScheduleRepository.ListSchedulesAsync" />
    public Task<IReadOnlyList<ScheduleDefinition>> ListAsync(CancellationToken cancellationToken = default) =>
        store.ListSchedulesAsync(cancellationToken);

    /// <summary>
    /// 校验并保存定时计划。
    /// </summary>
    /// <param name="schedule">计划配置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的配置。</returns>
    /// <remarks>没有填写时区时默认使用当前电脑的时区；无法识别的时区或无效的触发规则会直接拒绝，不会保存。</remarks>
    public Task<ScheduleDefinition> SaveAsync(ScheduleDefinition schedule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (!IsValidTrigger(schedule.Trigger))
        {
            throw new OperationValidationException(PeonyErrors.InvalidScheduleTrigger, "Invalid schedule trigger.", nameof(schedule));
        }

        string timeZoneId;
        if (string.IsNullOrWhiteSpace(schedule.TimeZoneId))
        {
            timeZoneId = TimeZoneResolver.GetLocalIanaId();
        }
        else if (TimeZoneResolver.IsValidTimeZoneId(schedule.TimeZoneId))
        {
            timeZoneId = TimeZoneResolver.ToIanaId(TimeZoneResolver.ResolveTimeZone(schedule.TimeZoneId));
        }
        else
        {
            throw new OperationValidationException(PeonyErrors.UnsupportedTimeZone, "Unsupported time zone identifier.", nameof(schedule));
        }

        ScheduleDefinition normalized = schedule with
        {
            Id = string.IsNullOrWhiteSpace(schedule.Id) ? $"sch-{Guid.CreateVersion7():N}" : schedule.Id,
            TimeZoneId = timeZoneId,
        };
        return this.SaveConfigurationAsync(normalized, cancellationToken);
    }

    /// <inheritdoc cref="IScheduleRepository.DeleteScheduleAsync" />
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        bool deleted = await store.DeleteScheduleAsync(id, cancellationToken).ConfigureAwait(false);
        if (deleted)
        {
            logger.LogInformation("Schedule {ScheduleId} configuration was deleted.", id);
        }

        return deleted;
    }

    /// <summary>
    /// 手动立即运行一次指定的定时计划，并等待它执行结束。
    /// </summary>
    /// <param name="id">计划编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>本次执行记录；找不到该计划时返回 <see langword="null"/>。</returns>
    /// <remarks>已暂停的计划只是不再到点自动运行，仍然允许手动立即执行。</remarks>
    public async Task<ScheduleRunRecord?> RunAsync(string id, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ScheduleDefinition> schedules = await store.ListSchedulesAsync(cancellationToken).ConfigureAwait(false);
        ScheduleDefinition? target = schedules.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        return target is null ? null : await executor.ExecuteAsync(target, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 读取最近的 50 条定时任务执行记录。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按时间倒序排列的执行记录列表。</returns>
    public Task<IReadOnlyList<ScheduleRunRecord>> ListRunsAsync(CancellationToken cancellationToken = default) =>
        store.ListScheduleRunsAsync(50, cancellationToken);

    /// <inheritdoc cref="ScheduleExecutor.ListActiveRuns" />
    public IReadOnlyList<ScheduleRunRecord> ListActiveRuns() => executor.ListActiveRuns();

    private async Task<ScheduleDefinition> SaveConfigurationAsync(ScheduleDefinition schedule, CancellationToken cancellationToken = default)
    {
        ScheduleDefinition saved = await store.UpsertScheduleAsync(schedule, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Schedule {ScheduleId} configuration was saved; enabled: {Enabled}.", saved.Id, saved.Enabled);
        return saved;
    }

    private static bool IsValidTrigger(ScheduleTrigger? trigger)
    {
        if (trigger is null)
        {
            return false;
        }

        if (trigger.Kind == ScheduleTriggerKind.Interval)
        {
            return trigger.StartAt is DateTimeOffset start && start.UtcTicks % TimeSpan.TicksPerMinute == 0
                && trigger.IntervalMinutes is > 0
                && trigger is { Time: null, Date: null, Weekdays: null, DayOfMonth: null };
        }

        if (trigger.Time is not TimeOnly time || time.Ticks % TimeSpan.TicksPerMinute != 0
            || trigger.StartAt is not null || trigger.IntervalMinutes is not null)
        {
            return false;
        }

        return trigger.Kind switch
        {
            ScheduleTriggerKind.Once => trigger is { Date: not null, Weekdays: null, DayOfMonth: null },
            ScheduleTriggerKind.Daily => trigger is { Date: null, Weekdays: null, DayOfMonth: null },
            ScheduleTriggerKind.Weekly => trigger is { Date: null, Weekdays: { Length: >= 1 and <= 7 } weekdays, DayOfMonth: null }
                && weekdays.All(Enum.IsDefined) && weekdays.Distinct().Count() == weekdays.Length,
            ScheduleTriggerKind.Monthly => trigger is { Date: null, Weekdays: null, DayOfMonth: >= 1 and <= 31 },
            _ => false,
        };
    }
}
