// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Channels.Slack;

/// <summary>
/// Slack Socket Mode 双向长连接宿主：通过 <c>apps.connections.open</c> 获取 WSS 地址并主动建立出站 WebSocket（零公网 IP），支持私聊、频道 <c>@Bot</c> 对话、Block Kit 审批按钮回调与断线指数退避重连。
/// </summary>
/// <param name="httpClientFactory">HTTP 客户端工厂。</param>
public sealed partial class SlackSocketModeHost(IHttpClientFactory httpClientFactory) : IBidirectionalChannelHost
{
    private const string OpenConnectionUrl = "https://slack.com/api/apps.connections.open";

    /// <inheritdoc />
    public async Task RunAsync(
        ChannelConfig channel,
        IReadOnlyDictionary<string, string> secrets,
        Func<InboundChannelMessage, CancellationToken, Task> onMessage,
        Func<InboundApprovalAction, CancellationToken, Task> onApprovalAction,
        Action<ChannelConnectionStatus> onStatusChanged,
        CancellationToken cancellationToken)
    {
        if (!secrets.TryGetValue(SlackChannelProvider.AppTokenKey, out string? appToken)
            || string.IsNullOrWhiteSpace(appToken)
            || !secrets.TryGetValue(SlackChannelProvider.BotTokenKey, out string? botToken)
            || string.IsNullOrWhiteSpace(botToken))
        {
            onStatusChanged(new ChannelConnectionStatus(
                channel.Id,
                channel.ProviderType,
                "error",
                "Socket Mode requires both App-Level Token (xapp-...) and Bot Token (xoxb-...).",
                DateTimeOffset.UtcNow));
            return;
        }

        int backoffSeconds = 2;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                onStatusChanged(new ChannelConnectionStatus(channel.Id, channel.ProviderType, "connecting", null, DateTimeOffset.UtcNow));
                Uri wsUri = await this.OpenSocketUrlAsync(appToken.Trim(), cancellationToken).ConfigureAwait(false);

                using ClientWebSocket socket = new();
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                await socket.ConnectAsync(wsUri, cancellationToken).ConfigureAwait(false);

                backoffSeconds = 2;
                onStatusChanged(new ChannelConnectionStatus(channel.Id, channel.ProviderType, "connected", "Socket Mode connected", DateTimeOffset.UtcNow));

                await ReceiveLoopAsync(channel.Id, socket, onMessage, onApprovalAction, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                onStatusChanged(new ChannelConnectionStatus(
                    channel.Id,
                    channel.ProviderType,
                    "error",
                    $"Reconnecting in {backoffSeconds}s ({ex.Message})",
                    DateTimeOffset.UtcNow));
                await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), cancellationToken).ConfigureAwait(false);
                backoffSeconds = Math.Min(backoffSeconds * 2, 60);
            }
        }
    }

    /// <summary>
    /// 解析一条 Slack Socket Mode 帧，提取需要立即 ACK 的 <c>envelope_id</c> 以及标准化的入站消息或审批动作。
    /// </summary>
    /// <param name="channelId">所属通道标识。</param>
    /// <param name="rawJson">Socket Mode 原始 JSON 文本。</param>
    /// <returns>解析结果。</returns>
    public static SlackSocketEnvelope ParseEnvelope(string channelId, string rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return new SlackSocketEnvelope(null, null, null, ShouldReconnect: false);
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(rawJson);
            JsonElement root = doc.RootElement;
            string? envelopeId = ReadString(root, "envelope_id");
            string? type = ReadString(root, "type");

            if (string.Equals(type, "disconnect", StringComparison.Ordinal))
            {
                return new SlackSocketEnvelope(envelopeId, null, null, ShouldReconnect: true);
            }

            if (!root.TryGetProperty("payload", out JsonElement payload) || payload.ValueKind != JsonValueKind.Object)
            {
                return new SlackSocketEnvelope(envelopeId, null, null, ShouldReconnect: false);
            }

            if (string.Equals(type, "events_api", StringComparison.Ordinal)
                && payload.TryGetProperty("event", out JsonElement evt)
                && evt.ValueKind == JsonValueKind.Object)
            {
                InboundChannelMessage? inbound = TryParseEvent(channelId, evt);
                return new SlackSocketEnvelope(envelopeId, inbound, null, ShouldReconnect: false);
            }

            if (string.Equals(type, "interactive", StringComparison.Ordinal))
            {
                InboundApprovalAction? approvalAction = TryParseInteractiveApproval(channelId, payload);
                return new SlackSocketEnvelope(envelopeId, null, approvalAction, ShouldReconnect: false);
            }

            return new SlackSocketEnvelope(envelopeId, null, null, ShouldReconnect: false);
        }
        catch (JsonException)
        {
            return new SlackSocketEnvelope(null, null, null, ShouldReconnect: false);
        }
    }

    private async Task<Uri> OpenSocketUrlAsync(string appToken, CancellationToken cancellationToken)
    {
        HttpClient client = httpClientFactory.CreateClient("slack-channel");
        using HttpRequestMessage req = new(HttpMethod.Post, OpenConnectionUrl);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", appToken);
        req.Content = new StringContent("{}", Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await client.SendAsync(req, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"apps.connections.open returned HTTP {(int)response.StatusCode}");
        }

        using JsonDocument doc = JsonDocument.Parse(body);
        bool ok = doc.RootElement.TryGetProperty("ok", out JsonElement okProp) && okProp.GetBoolean();
        if (!ok)
        {
            string err = ReadString(doc.RootElement, "error") ?? "unknown_error";
            throw new InvalidOperationException($"Slack Socket Mode error: {err}");
        }

        string? url = ReadString(doc.RootElement, "url");
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? wsUri))
        {
            throw new InvalidOperationException("Slack did not return a valid WebSocket URL.");
        }

        return wsUri;
    }

    private static async Task ReceiveLoopAsync(
        string channelId,
        ClientWebSocket socket,
        Func<InboundChannelMessage, CancellationToken, Task> onMessage,
        Func<InboundApprovalAction, CancellationToken, Task> onApprovalAction,
        CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[16 * 1024];
        using MemoryStream frameStream = new();

        while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            frameStream.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                frameStream.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text)
            {
                continue;
            }

            string json = Encoding.UTF8.GetString(frameStream.GetBuffer(), 0, (int)frameStream.Length);
            SlackSocketEnvelope parsed = ParseEnvelope(channelId, json);

            if (!string.IsNullOrWhiteSpace(parsed.EnvelopeId))
            {
                byte[] ackBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { envelope_id = parsed.EnvelopeId }, JsonDefaults.Web));
                await socket.SendAsync(ackBytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken).ConfigureAwait(false);
            }

            if (parsed.ShouldReconnect)
            {
                return;
            }

            if (parsed.Message is { } inboundMessage)
            {
                _ = Task.Run(() => onMessage(inboundMessage, cancellationToken), CancellationToken.None);
            }
            else if (parsed.ApprovalAction is { } approvalAction)
            {
                _ = Task.Run(() => onApprovalAction(approvalAction, cancellationToken), CancellationToken.None);
            }
        }
    }

    private static InboundChannelMessage? TryParseEvent(string channelId, JsonElement evt)
    {
        // 忽略机器人自身或其他机器人消息，防止死循环。
        if (!string.IsNullOrWhiteSpace(ReadString(evt, "bot_id"))
            || !string.IsNullOrWhiteSpace(ReadString(evt, "subtype")))
        {
            return null;
        }

        string? eventType = ReadString(evt, "type");
        string? channelType = ReadString(evt, "channel_type");
        bool isMention = string.Equals(eventType, "app_mention", StringComparison.Ordinal);
        bool isDirectMessage = string.Equals(eventType, "message", StringComparison.Ordinal)
            && string.Equals(channelType, "im", StringComparison.Ordinal);

        if (!isMention && !isDirectMessage)
        {
            return null;
        }

        string? externalChatId = ReadString(evt, "channel");
        string? senderId = ReadString(evt, "user");
        string? rawText = ReadString(evt, "text");
        if (string.IsNullOrWhiteSpace(externalChatId) || string.IsNullOrWhiteSpace(senderId) || string.IsNullOrWhiteSpace(rawText))
        {
            return null;
        }

        string cleanedText = BotMentionRegex().Replace(rawText, string.Empty).Trim();
        if (string.IsNullOrEmpty(cleanedText))
        {
            return null;
        }

        string? ts = ReadString(evt, "ts");
        string? threadTs = ReadString(evt, "thread_ts") ?? ts;

        return new InboundChannelMessage(
            channelId,
            externalChatId,
            threadTs,
            senderId,
            null,
            cleanedText,
            ts);
    }

    private static InboundApprovalAction? TryParseInteractiveApproval(string channelId, JsonElement payload)
    {
        if (!string.Equals(ReadString(payload, "type"), "block_actions", StringComparison.Ordinal)
            || !payload.TryGetProperty("actions", out JsonElement actions)
            || actions.ValueKind != JsonValueKind.Array
            || actions.GetArrayLength() == 0)
        {
            return null;
        }

        JsonElement firstAction = actions[0];
        string? value = ReadString(firstAction, "value");
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string[] parts = value.Split(':', 2);
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out Guid approvalId))
        {
            return null;
        }

        ApprovalAction decision = parts[1] switch
        {
            "allow_once" => ApprovalAction.AllowOnce,
            "allow_session" => ApprovalAction.AllowSession,
            "deny" => ApprovalAction.Deny,
            _ => ApprovalAction.Deny,
        };

        string? senderId = payload.TryGetProperty("user", out JsonElement userObj) ? ReadString(userObj, "id") : null;
        string? chatId = payload.TryGetProperty("channel", out JsonElement chanObj) ? ReadString(chanObj, "id") : null;
        string? threadTs = payload.TryGetProperty("message", out JsonElement msgObj)
            ? ReadString(msgObj, "thread_ts") ?? ReadString(msgObj, "ts")
            : null;

        if (string.IsNullOrWhiteSpace(senderId) || string.IsNullOrWhiteSpace(chatId))
        {
            return null;
        }

        return new InboundApprovalAction(channelId, chatId, threadTs, senderId, approvalId, decision);
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement prop)
        && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    [GeneratedRegex(@"^<@[A-Z0-9]+>\s*", RegexOptions.IgnoreCase)]
    private static partial Regex BotMentionRegex();
}

/// <summary>
/// 表示解析后的单条 Slack Socket Mode 帧。
/// </summary>
/// <param name="EnvelopeId">需回发 ACK 的信封标识。</param>
/// <param name="Message">解析出的标准化用户消息；非消息帧时为空。</param>
/// <param name="ApprovalAction">解析出的审批交互动作；非交互帧时为空。</param>
/// <param name="ShouldReconnect">Slack 要求断开并重连时为 <see langword="true"/>。</param>
public sealed record SlackSocketEnvelope(
    string? EnvelopeId,
    InboundChannelMessage? Message,
    InboundApprovalAction? ApprovalAction,
    bool ShouldReconnect);
