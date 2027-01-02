// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 定义可扩展的工作空间全局搜索源策略接口。
/// </summary>
public interface IWorkspaceSearchSource
{
    /// <summary>获取搜索源所属范围标识（<c>tasks</c> / <c>artifacts</c> / <c>schedules</c>）。</summary>
    string Scope { get; }

    /// <summary>按关键词检索匹配的条目。</summary>
    /// <param name="query">已去除首尾空白的关键词；为空时返回最近条目。</param>
    /// <param name="limit">最大返回条数。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按时间倒序排列的命中列表。</returns>
    Task<IReadOnlyList<WorkspaceSearchHit>> SearchAsync(string? query, int limit, CancellationToken cancellationToken = default);
}
