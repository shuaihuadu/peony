// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示一条标准化的出站通知消息（如定时任务结果或测试推送）。
/// </summary>
/// <param name="Title">通知标题。</param>
/// <param name="Body">通知正文（支持基础 Markdown）。</param>
/// <param name="Severity">通知级别（<c>info</c> / <c>success</c> / <c>warning</c> / <c>error</c>）。</param>
/// <param name="TargetChatId">可选的覆盖目标频道/会话 ID；为空时使用通道默认配置。</param>
/// <param name="ThreadId">可选的回复线程 ID。</param>
public sealed record OutboundNotificationMessage(
    string Title,
    string Body,
    string Severity = "info",
    string? TargetChatId = null,
    string? ThreadId = null);
