// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述已注册智能体及其本机可用状态。
/// </summary>
/// <param name="Descriptor">获取智能体静态描述。</param>
/// <param name="Availability">获取本机可用性探测结果。</param>
/// <param name="CustomExecutablePath">获取用户手动指定或安装器固定的本地 CLI 可执行文件路径（如未配置则为 <see langword="null"/>）。</param>
/// <param name="ResolvedExecutablePath">获取当前实际解析到的本地 CLI 可执行文件路径（内置或未检测到时为 <see langword="null"/>）。</param>
public sealed record AgentRegisterStatus(
    AgentDescriptor Descriptor,
    AgentAvailability Availability,
    string? CustomExecutablePath = null,
    string? ResolvedExecutablePath = null);
