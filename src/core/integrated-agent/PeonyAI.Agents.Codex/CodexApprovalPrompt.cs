// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Agents.Codex;

/// <summary>
/// 表示 Codex 运行时发来的一次需要用户确认的操作请求。
/// </summary>
/// <param name="JsonRpcId">获取用于把确认结果回传给 Codex 的原始请求编号（JSON-RPC ID）。</param>
/// <param name="Title">获取显示在确认卡片上的标题。</param>
/// <param name="Preview">获取即将执行的命令或改动预览，方便用户决定是否放行。</param>
public sealed record CodexApprovalPrompt(object JsonRpcId, string Title, string Preview);
