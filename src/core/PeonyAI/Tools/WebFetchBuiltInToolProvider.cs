// Copyright (c) ShuaiHua Du. All rights reserved.

using System.Net;

namespace PeonyAI;

/// <summary>
/// 系统内置工具：抓取公开网页正文并转为纯文本（带体积限制、超时与回环/内网地址拦截）。
/// </summary>
/// <param name="httpClientFactory">HTTP 客户端工厂。</param>
public sealed partial class WebFetchBuiltInToolProvider(IHttpClientFactory httpClientFactory) : IBuiltInToolProvider
{
    private const int MaxResponseBytes = 256 * 1024;
    private const int MaxReturnedChars = 16_000;

    /// <inheritdoc />
    public BuiltInToolDescriptor Descriptor { get; } = new(
        "builtin-web-fetch",
        "网页正文抓取",
        "获取公开 HTTP/HTTPS 网页的文本内容，用于检索资料与文档。",
        Enabled: true);

    /// <inheritdoc />
    public AITool CreateTool(BuiltInToolExecutionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return AIFunctionFactory.Create(
            (string url, CancellationToken ct) => this.FetchAsync(url, context.EmitEvent, ct),
            "web_fetch",
            "Fetch a public http/https web page and return its cleaned plain text content.");
    }

    internal async Task<string> FetchAsync(
        [Description("Public http:// or https:// URL to fetch.")] string url,
        Action<AgentRunEvent> emitEvent,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return "Invalid URL: only absolute http:// and https:// URLs are supported.";
        }

        if (IsBlockedHost(uri.Host))
        {
            return "Blocked URL: local loopback or private network addresses are not allowed.";
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            HttpClient client = httpClientFactory.CreateClient("model-api");
            using HttpRequestMessage req = new(HttpMethod.Get, uri);
            req.Headers.UserAgent.ParseAdd("PeonyAI/1.0");
            using HttpResponseMessage response = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase}) while fetching {uri}.";
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using MemoryStream buffer = new();
            byte[] chunk = new byte[8192];
            int total = 0;
            while (total < MaxResponseBytes)
            {
                int read = await stream.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, MaxResponseBytes - total)), timeout.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                buffer.Write(chunk, 0, read);
                total += read;
            }

            string raw = Encoding.UTF8.GetString(buffer.ToArray());
            string text = ExtractPlainText(raw);
            if (text.Length > MaxReturnedChars)
            {
                text = $"{text[..MaxReturnedChars]}\n...(truncated)";
            }

            emitEvent(new StepUpdatedEvent(
                $"webfetch-{Guid.CreateVersion7():N}",
                $"已抓取网页正文：{uri.Host}",
                uri.ToString(),
                true)
            { ToolStatus = "completed" });

            return string.IsNullOrWhiteSpace(text) ? "(empty page content)" : text;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return $"Failed to fetch {uri}: {ex.Message}";
        }
    }

    internal static bool IsBlockedHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return true;
        }

        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (IPAddress.TryParse(host, out IPAddress? ip))
        {
            if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal)
            {
                return true;
            }

            byte[] bytes = ip.GetAddressBytes();
            if (bytes.Length == 4)
            {
                return bytes[0] == 10
                    || bytes[0] == 127
                    || (bytes[0] == 169 && bytes[1] == 254)
                    || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                    || (bytes[0] == 192 && bytes[1] == 168);
            }
        }

        return false;
    }

    internal static string ExtractPlainText(string html)
    {
        string cleaned = ScriptStyleRegex().Replace(html, " ");
        cleaned = HtmlTagRegex().Replace(cleaned, " ");
        cleaned = WebUtility.HtmlDecode(cleaned);
        return WhitespaceRegex().Replace(cleaned, " ").Trim();
    }

    [GeneratedRegex(@"<(script|style|noscript)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptStyleRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex WhitespaceRegex();
}
