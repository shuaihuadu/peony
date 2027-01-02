// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示分配给特定智能体角色槽位的模型目标。
/// </summary>
/// <param name="ProviderId">获取模型提供方标识。</param>
/// <param name="ModelId">获取可选的模型或部署名称；为空时使用该提供方的默认模型。</param>
public sealed record AgentModelTarget(string ProviderId, string? ModelId = null);
