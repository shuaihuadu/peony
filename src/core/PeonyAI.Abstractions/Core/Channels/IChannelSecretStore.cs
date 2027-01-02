// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 进程内消息通道敏感凭据存储契约（支持每个通道按字段名保存多个密钥，如 <c>botToken</c>、<c>appToken</c>、<c>webhookUrl</c>）。
/// </summary>
public interface IChannelSecretStore
{
    /// <summary>获取指定通道的全部敏感凭据键值副本。</summary>
    IReadOnlyDictionary<string, string> GetSecrets(string channelId);

    /// <summary>设置或清除指定通道的某个敏感凭据字段。</summary>
    void SetSecret(string channelId, string fieldKey, string? secretValue);

    /// <summary>批量替换或更新指定通道的敏感凭据字段。</summary>
    void SetSecrets(string channelId, IReadOnlyDictionary<string, string?> secrets);

    /// <summary>清除指定通道的全部进程内凭据。</summary>
    void ClearChannel(string channelId);

    /// <summary>查询指定通道已配置了哪些敏感字段键名（不回显密文值）。</summary>
    IReadOnlyList<string> ListConfiguredSecretKeys(string channelId);
}
