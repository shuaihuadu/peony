// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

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
