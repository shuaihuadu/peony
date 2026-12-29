// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Endpoints.Requests;

/// <summary>
/// 表示向本地宿主进程内存同步模型提供方密钥的请求体，支持单个主密钥或云厂商的多键密钥包。
/// </summary>
/// <param name="Secret">获取模型 API Key 或 Entra ID 客户端密钥；为 <see langword="null"/> 时清空或改用 <paramref name="Secrets"/>。</param>
/// <param name="Secrets">获取可选的命名密钥键值对集合；传入时按多键凭据包保存。</param>
public sealed record SetModelSecretRequest(
    string? Secret = null,
    IReadOnlyDictionary<string, string>? Secrets = null);
