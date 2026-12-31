// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 进程内消息通道多字段敏感凭据存储；所有凭据持久化由 Electron <c>safeStorage</c> 托管并在宿主连通后同步到本存储。
/// </summary>
public sealed class InMemoryChannelSecretStore : IChannelSecretStore
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, string>> _secrets =
        new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> GetSecrets(string channelId)
    {
        if (string.IsNullOrWhiteSpace(channelId)
            || !this._secrets.TryGetValue(channelId.Trim(), out ConcurrentDictionary<string, string>? fields))
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        return new Dictionary<string, string>(fields, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public void SetSecret(string channelId, string fieldKey, string? secretValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldKey);
        string normalizedChannel = channelId.Trim();
        string normalizedField = fieldKey.Trim();

        if (string.IsNullOrWhiteSpace(secretValue))
        {
            if (this._secrets.TryGetValue(normalizedChannel, out ConcurrentDictionary<string, string>? existing))
            {
                existing.TryRemove(normalizedField, out _);
            }

            return;
        }

        ConcurrentDictionary<string, string> bucket = this._secrets.GetOrAdd(
            normalizedChannel,
            static _ => new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        bucket[normalizedField] = secretValue.Trim();
    }

    /// <inheritdoc />
    public void SetSecrets(string channelId, IReadOnlyDictionary<string, string?> secrets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        ArgumentNullException.ThrowIfNull(secrets);
        foreach (KeyValuePair<string, string?> pair in secrets)
        {
            if (!string.IsNullOrWhiteSpace(pair.Key))
            {
                this.SetSecret(channelId, pair.Key, pair.Value);
            }
        }
    }

    /// <inheritdoc />
    public void ClearChannel(string channelId)
    {
        if (!string.IsNullOrWhiteSpace(channelId))
        {
            this._secrets.TryRemove(channelId.Trim(), out _);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> ListConfiguredSecretKeys(string channelId)
    {
        if (string.IsNullOrWhiteSpace(channelId)
            || !this._secrets.TryGetValue(channelId.Trim(), out ConcurrentDictionary<string, string>? fields))
        {
            return [];
        }

        return [.. fields.Keys.Order(StringComparer.OrdinalIgnoreCase)];
    }
}
