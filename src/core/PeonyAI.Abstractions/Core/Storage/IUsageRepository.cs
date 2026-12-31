// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 定义 Token 用量投影记录的持久化与统计查询契约。
/// </summary>
public interface IUsageRepository
{
    /// <summary>
    /// 记录一轮对话完成的 Token 用量。
    /// </summary>
    /// <param name="record">用量记录。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task RecordAsync(UsageRecord record, CancellationToken cancellationToken = default);

    /// <summary>
    /// 查询指定时间窗口内的 Token 用量汇总。
    /// </summary>
    /// <param name="days">最近天数（例如 1、7、30）；为空时统计全部历史。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>聚合后的用量汇总。</returns>
    Task<UsageSummary> GetSummaryAsync(int? days = null, CancellationToken cancellationToken = default);
}
