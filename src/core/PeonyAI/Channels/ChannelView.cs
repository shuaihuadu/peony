// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示对外暴露的消息通道视图（包含非敏感配置、已配置的密钥字段名及实时连接状态，绝不回显密钥值）。
/// </summary>
/// <param name="Config">通道非敏感配置。</param>
/// <param name="ConfiguredSecretKeys">进程内已同步的敏感字段键名列表。</param>
/// <param name="Status">当前连接状态。</param>
public sealed record ChannelView(
    ChannelConfig Config,
    IReadOnlyList<string> ConfiguredSecretKeys,
    ChannelConnectionStatus Status);
