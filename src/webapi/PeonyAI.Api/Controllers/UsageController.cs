// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>Token 用量统计接口。</summary>
/// <param name="usageRepository">Token 用量投影仓储。</param>
[ApiController]
[Route("api/usage")]
public sealed class UsageController(IUsageRepository usageRepository) : ControllerBase
{
    /// <summary>查询指定时间窗口或自定义起止日期内的 Token 用量汇总。</summary>
    /// <param name="days">最近天数（例如 1、7、30）；省略且未指定起止日期时返回全部历史。</param>
    /// <param name="from">可选的起始日期（<c>yyyy-MM-dd</c> 或 ISO 8601 时间戳，包含）。</param>
    /// <param name="to">可选的结束日期（<c>yyyy-MM-dd</c> 包含当天，或 ISO 8601 时间戳）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按全局、智能体、模型和日期聚合的 Token 用量汇总。</returns>
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummaryAsync(
        [FromQuery] int? days = null,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        CancellationToken cancellationToken = default)
    {
        if (days is <= 0 or > 3650)
        {
            return this.BadRequest(new { error = "days must be between 1 and 3650." });
        }

        if (!TryParseBound(from, isUpperBound: false, out DateTimeOffset? fromUtc))
        {
            return this.BadRequest(new { error = "Invalid 'from' date format. Use yyyy-MM-dd or ISO 8601." });
        }

        if (!TryParseBound(to, isUpperBound: true, out DateTimeOffset? toExclusiveUtc))
        {
            return this.BadRequest(new { error = "Invalid 'to' date format. Use yyyy-MM-dd or ISO 8601." });
        }

        if (fromUtc is not null && toExclusiveUtc is not null && fromUtc >= toExclusiveUtc)
        {
            return this.BadRequest(new { error = "'from' date must be earlier than or equal to 'to' date." });
        }

        UsageSummary summary = await usageRepository
            .GetSummaryAsync(days, fromUtc, toExclusiveUtc, cancellationToken)
            .ConfigureAwait(false);
        return this.Ok(summary);
    }

    private static bool TryParseBound(string? raw, bool isUpperBound, out DateTimeOffset? result)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            result = null;
            return true;
        }

        string trimmed = raw.Trim();
        if (DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly dateOnly))
        {
            DateOnly target = isUpperBound ? dateOnly.AddDays(1) : dateOnly;
            result = new DateTimeOffset(target.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            return true;
        }

        if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset dto))
        {
            result = dto.ToUniversalTime();
            return true;
        }

        result = null;
        return false;
    }
}
