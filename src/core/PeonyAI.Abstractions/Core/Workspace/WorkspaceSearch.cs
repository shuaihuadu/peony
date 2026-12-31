// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示工作空间全局搜索中的单条命中结果。
/// </summary>
/// <param name="Category">结果分类（<c>task</c> / <c>artifact</c> / <c>schedule</c>）。</param>
/// <param name="Id">结果唯一标识。</param>
/// <param name="Title">展示主标题。</param>
/// <param name="Subtitle">展示副标题或路径/提示词摘要。</param>
/// <param name="TaskId">关联的任务标识（聊天会话或产物所属任务）。</param>
/// <param name="AgentId">关联的智能体标识。</param>
/// <param name="Status">关联状态（如任务状态或定时任务启停状态）。</param>
/// <param name="UpdatedAt">最近更新时间（UTC）。</param>
public sealed record WorkspaceSearchHit(
    string Category,
    string Id,
    string Title,
    string? Subtitle,
    Guid? TaskId,
    string? AgentId,
    string? Status,
    DateTimeOffset UpdatedAt);

/// <summary>
/// 表示工作空间全局搜索的聚合响应。
/// </summary>
/// <param name="Query">本次查询关键词。</param>
/// <param name="Scope">本次查询范围（<c>all</c> / <c>tasks</c> / <c>artifacts</c> / <c>schedules</c>）。</param>
/// <param name="Tasks">命中的聊天会话列表。</param>
/// <param name="Artifacts">命中的产物文件列表。</param>
/// <param name="Schedules">命中的定时任务列表。</param>
public sealed record WorkspaceSearchResponse(
    string Query,
    string Scope,
    IReadOnlyList<WorkspaceSearchHit> Tasks,
    IReadOnlyList<WorkspaceSearchHit> Artifacts,
    IReadOnlyList<WorkspaceSearchHit> Schedules);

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
