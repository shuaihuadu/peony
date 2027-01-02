// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 基于进程内线程安全字典实现的模型密钥存储，支持单密钥与多键密钥包，避免密钥落入数据库或明文配置文件。
/// </summary>
public sealed class InMemoryModelSecretStore : IModelSecretStore
{
    internal const string DefaultSecretKey = "secret";
    private static readonly IReadOnlyDictionary<string, string> emptySecrets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, Dictionary<string, string>> _secrets = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public void SetSecret(string providerId, string? secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        if (string.IsNullOrWhiteSpace(secret))
        {
            this._secrets.TryRemove(providerId, out _);
            return;
        }

        this._secrets[providerId] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [DefaultSecretKey] = secret.Trim(),
        };
    }

    /// <inheritdoc />
    public string? GetSecret(string providerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        if (!this._secrets.TryGetValue(providerId, out Dictionary<string, string>? bag) || bag.Count == 0)
        {
            return null;
        }

        if (bag.TryGetValue(DefaultSecretKey, out string? primary))
        {
            return primary;
        }

        if (bag.TryGetValue("apiKey", out string? apiKey))
        {
            return apiKey;
        }

        if (bag.TryGetValue("clientSecret", out string? clientSecret))
        {
            return clientSecret;
        }

        return bag.Values.FirstOrDefault();
    }

    /// <inheritdoc />
    public bool HasSecret(string providerId)
    {
        return !string.IsNullOrWhiteSpace(this.GetSecret(providerId));
    }

    /// <inheritdoc />
    public void SetSecrets(string providerId, IReadOnlyDictionary<string, string>? secrets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        if (secrets is null || secrets.Count == 0)
        {
            this._secrets.TryRemove(providerId, out _);
            return;
        }

        Dictionary<string, string> normalized = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in secrets)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
            {
                continue;
            }

            normalized[pair.Key.Trim()] = pair.Value.Trim();
        }

        if (normalized.Count == 0)
        {
            this._secrets.TryRemove(providerId, out _);
            return;
        }

        this._secrets[providerId] = normalized;
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> GetSecrets(string providerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        return this._secrets.TryGetValue(providerId, out Dictionary<string, string>? bag)
            ? new Dictionary<string, string>(bag, StringComparer.OrdinalIgnoreCase)
            : emptySecrets;
    }
}
