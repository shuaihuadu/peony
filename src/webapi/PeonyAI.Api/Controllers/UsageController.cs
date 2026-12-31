// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>Token 用量统计接口。</summary>
/// <param name="usageRepository">Token 用量投影仓储。</param>
[ApiController]
[Route("api/usage")]
public sealed class UsageController(IUsageRepository usageRepository) : ControllerBase
{
    /// <summary>查询指定时间窗口内的 Token 用量汇总。</summary>
    /// <param name="days">最近天数（例如 1、7、30）；省略时返回全部历史。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按全局、智能体、模型和日期聚合的 Token 用量汇总。</returns>
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummaryAsync([FromQuery] int? days = null, CancellationToken cancellationToken = default)
    {
        if (days is <= 0 or > 3650)
        {
            return this.BadRequest(new { error = "days must be between 1 and 3650." });
        }

        UsageSummary summary = await usageRepository.GetSummaryAsync(days, cancellationToken).ConfigureAwait(false);
        return this.Ok(summary);
    }
}
