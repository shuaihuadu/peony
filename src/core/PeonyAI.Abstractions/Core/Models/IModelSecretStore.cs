// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 在本地宿主进程内存中维护模型提供方的敏感凭据（由桌面端系统安全存储按需同步，不落盘）。
/// </summary>
public interface IModelSecretStore
{
    /// <summary>
    /// 设置或更新指定模型提供方的单个主密钥（如 API Key 或客户端密钥）。
    /// </summary>
    /// <param name="providerId">模型提供方编号。</param>
    /// <param name="secret">密钥明文；为空时清除该提供方的所有已存密钥。</param>
    void SetSecret(string providerId, string? secret);

    /// <summary>
    /// 获取指定模型提供方的单个主密钥。
    /// </summary>
    /// <param name="providerId">模型提供方编号。</param>
    /// <returns>对应的密钥明文；未配置时返回 <see langword="null"/>。</returns>
    string? GetSecret(string providerId);

    /// <summary>
    /// 检查指定模型提供方是否已在内存中配置了任意有效密钥。
    /// </summary>
    /// <param name="providerId">模型提供方编号。</param>
    /// <returns>存在非空密钥时返回 <see langword="true"/>。</returns>
    bool HasSecret(string providerId);

    /// <summary>
    /// 为指定模型提供方设置一组命名密钥（例如云厂商的多段凭据）；传入空集合时清除已有密钥。
    /// </summary>
    /// <param name="providerId">模型提供方编号。</param>
    /// <param name="secrets">命名密钥键值对；为空或不含有效值时移除已存密钥。</param>
    void SetSecrets(string providerId, IReadOnlyDictionary<string, string>? secrets);

    /// <summary>
    /// 获取指定模型提供方的全部命名密钥。
    /// </summary>
    /// <param name="providerId">模型提供方编号。</param>
    /// <returns>只读密钥字典；未配置时返回空字典。</returns>
    IReadOnlyDictionary<string, string> GetSecrets(string providerId);
}
