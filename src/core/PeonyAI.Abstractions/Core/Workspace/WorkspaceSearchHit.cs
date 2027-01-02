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
