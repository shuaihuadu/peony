// Copyright (c) ShuaiHua Du. All rights reserved.

using System.Text.RegularExpressions;

namespace PeonyAI.Services;

/// <summary>
/// 进程内脱敏宿主日志环形缓冲区：供桌面端「设置 → 其他」在开发态（Aspire）与打包态统一查看运行日志。
/// </summary>
public sealed partial class HostLogBuffer : ILoggerProvider
{
    private const int MaxEntries = 200;
    private readonly Lock _sync = new();
    private readonly Queue<string> _entries = new(MaxEntries);

    /// <summary>
    /// 获取当前缓存的最近宿主日志列表（按时间顺序）。
    /// </summary>
    /// <returns>脱敏后的日志行集合。</returns>
    public IReadOnlyList<string> GetEntries()
    {
        lock (this._sync)
        {
            return [.. this._entries];
        }
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new BufferLogger(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    internal void Append(LogLevel level, string categoryName, string message, Exception? exception)
    {
        string shortCategory = ShortenCategory(categoryName);
        string levelTag = level switch
        {
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERR ",
            LogLevel.Critical => "CRIT",
            _ => "INFO",
        };
        string timestamp = DateTimeOffset.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        string sanitizedMessage = Sanitize(message);
        string line = exception is null
            ? $"[{timestamp}] [{levelTag}] {shortCategory}: {sanitizedMessage}"
            : $"[{timestamp}] [{levelTag}] {shortCategory}: {sanitizedMessage} | {exception.GetType().Name}: {Sanitize(exception.Message)}";

        lock (this._sync)
        {
            if (this._entries.Count >= MaxEntries)
            {
                this._entries.Dequeue();
            }

            this._entries.Enqueue(line);
        }
    }

    private static string ShortenCategory(string categoryName)
    {
        int lastDot = categoryName.LastIndexOf('.');
        return lastDot >= 0 && lastDot < categoryName.Length - 1
            ? categoryName[(lastDot + 1)..]
            : categoryName;
    }

    private static string Sanitize(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        string singleLine = input.Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ');
        singleLine = BearerTokenRegex().Replace(singleLine, "$1<REDACTED>");
        singleLine = KeyValueSecretRegex().Replace(singleLine, "$1<REDACTED>");
        return singleLine;
    }

    [GeneratedRegex(@"(Bearer\s+)[A-Za-z0-9._~+/=-]+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"((?:api[_-]?key|x-api-key|x-peonyai-token|authorization|secret|password)\s*[:=]\s*)[^\s,;""]+", RegexOptions.IgnoreCase)]
    private static partial Regex KeyValueSecretRegex();

    private sealed class BufferLogger(HostLogBuffer owner, string categoryName) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel)
        {
            if (logLevel < LogLevel.Information || logLevel == LogLevel.None)
            {
                return false;
            }

            // 过滤高频框架逐请求/SQL 信息日志，仅保留 PeonyAI 业务信息、宿主生命周期及全部 Warning/Error。
            if (logLevel < LogLevel.Warning
                && !categoryName.StartsWith("PeonyAI", StringComparison.OrdinalIgnoreCase)
                && !categoryName.StartsWith("Microsoft.Hosting.Lifetime", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!this.IsEnabled(logLevel))
            {
                return;
            }

            string message = formatter(state, exception);
            if (string.IsNullOrWhiteSpace(message) && exception is null)
            {
                return;
            }

            owner.Append(logLevel, categoryName, message, exception);
        }
    }
}
