// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Channels.Slack;

/// <summary>
/// Slack 出站消息发送器：优先使用 Bot Token (<c>chat.postMessage</c>) 支持线程回复与 Block Kit 审批按钮，未配置 Bot Token 时回退到 Incoming Webhook。
/// </summary>
/// <param name="httpClientFactory">HTTP 客户端工厂。</param>
public sealed class SlackOutboundSender(IHttpClientFactory httpClientFactory) : IOutboundChannelSender
{
    private const string PostMessageUrl = "https://slack.com/api/chat.postMessage";

    /// <inheritdoc />
    public async Task<ChannelSendResult> SendAsync(
        ChannelConfig channel,
        IReadOnlyDictionary<string, string> secrets,
        OutboundNotificationMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(message);

        string formattedText = FormatText(message);
        string? botToken = GetSecret(secrets, SlackChannelProvider.BotTokenKey);
        string? targetChannel = !string.IsNullOrWhiteSpace(message.TargetChatId)
            ? message.TargetChatId.Trim()
            : GetOption(channel, SlackChannelProvider.DefaultChannelIdKey);

        if (!string.IsNullOrWhiteSpace(botToken) && !string.IsNullOrWhiteSpace(targetChannel))
        {
            Dictionary<string, object?> payload = new()
            {
                ["channel"] = targetChannel,
                ["text"] = formattedText,
            };
            if (!string.IsNullOrWhiteSpace(message.ThreadId))
            {
                payload["thread_ts"] = message.ThreadId.Trim();
            }

            return await this.PostWebApiAsync(botToken, payload, cancellationToken).ConfigureAwait(false);
        }

        string? webhookUrl = GetSecret(secrets, SlackChannelProvider.WebhookUrlKey);
        if (!string.IsNullOrWhiteSpace(webhookUrl))
        {
            return await this.PostWebhookAsync(webhookUrl, formattedText, cancellationToken).ConfigureAwait(false);
        }

        return new ChannelSendResult(
            false,
            "Slack channel requires either an Incoming Webhook URL or a Bot Token + Default Channel ID.");
    }

    /// <inheritdoc />
    public async Task<ChannelSendResult> SendApprovalPromptAsync(
        ChannelConfig channel,
        IReadOnlyDictionary<string, string> secrets,
        string chatId,
        string? threadId,
        ApprovalRequiredEvent approval,
        CancellationToken cancellationToken = default)
    {
        string? botToken = GetSecret(secrets, SlackChannelProvider.BotTokenKey);
        if (string.IsNullOrWhiteSpace(botToken) || string.IsNullOrWhiteSpace(chatId))
        {
            return await this.SendAsync(
                channel,
                secrets,
                new OutboundNotificationMessage(
                    $"需要确认：{approval.Title}",
                    $"{approval.Description}\n请回复 `/approve {approval.ApprovalId:N}` 允许或 `/deny {approval.ApprovalId:N}` 拒绝。",
                    "warning",
                    chatId,
                    threadId),
                cancellationToken).ConfigureAwait(false);
        }

        object[] blocks = BuildApprovalBlocks(approval);
        Dictionary<string, object?> payload = new()
        {
            ["channel"] = chatId.Trim(),
            ["text"] = $"需要确认：{approval.Title} — {approval.Description}",
            ["blocks"] = blocks,
        };
        if (!string.IsNullOrWhiteSpace(threadId))
        {
            payload["thread_ts"] = threadId.Trim();
        }

        return await this.PostWebApiAsync(botToken, payload, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 构造 Slack Block Kit 审批交互卡片载荷（包含允许一次、本会话允许与拒绝三个按钮）。
    /// </summary>
    /// <param name="approval">审批事件。</param>
    /// <returns>Block Kit 块数组。</returns>
    public static object[] BuildApprovalBlocks(ApprovalRequiredEvent approval)
    {
        string approvalId = approval.ApprovalId.ToString("N");
        string preview = string.IsNullOrWhiteSpace(approval.Preview)
            ? string.Empty
            : approval.Preview.Length > 400
                ? $"\n```{approval.Preview[..400]}…```"
                : $"\n```{approval.Preview}```";

        List<object> buttons =
        [
            new
            {
                type = "button",
                text = new { type = "plain_text", text = "允许执行" },
                style = "primary",
                action_id = "peony_approve_once",
                value = $"{approvalId}:allow_once",
            },
        ];

        if (!approval.SingleUse)
        {
            buttons.Add(new
            {
                type = "button",
                text = new { type = "plain_text", text = "本次任务都允许" },
                action_id = "peony_approve_session",
                value = $"{approvalId}:allow_session",
            });
        }

        buttons.Add(new
        {
            type = "button",
            text = new { type = "plain_text", text = "先不执行" },
            style = "danger",
            action_id = "peony_approve_deny",
            value = $"{approvalId}:deny",
        });

        return
        [
            new
            {
                type = "section",
                text = new
                {
                    type = "mrkdwn",
                    text = $"*需要确认：{approval.Title}*\n{approval.Description}{preview}",
                },
            },
            new
            {
                type = "actions",
                elements = buttons,
            },
        ];
    }

    private async Task<ChannelSendResult> PostWebApiAsync(
        string botToken,
        Dictionary<string, object?> payload,
        CancellationToken cancellationToken)
    {
        HttpClient client = httpClientFactory.CreateClient("slack-channel");
        using HttpRequestMessage req = new(HttpMethod.Post, PostMessageUrl);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", botToken);
        req.Content = new StringContent(JsonSerializer.Serialize(payload, JsonDefaults.Web), Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await client.SendAsync(req, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return new ChannelSendResult(false, $"Slack Web API HTTP {(int)response.StatusCode}.");
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            bool ok = doc.RootElement.TryGetProperty("ok", out JsonElement okProp) && okProp.GetBoolean();
            if (!ok)
            {
                string err = doc.RootElement.TryGetProperty("error", out JsonElement errProp) ? errProp.GetString() ?? "unknown_error" : "unknown_error";
                return new ChannelSendResult(false, $"Slack API error: {err}.");
            }

            string? ts = doc.RootElement.TryGetProperty("ts", out JsonElement tsProp) ? tsProp.GetString() : null;
            return new ChannelSendResult(true, "Sent via Slack Web API.", ts);
        }
        catch (JsonException)
        {
            return new ChannelSendResult(false, "Invalid JSON response from Slack Web API.");
        }
    }

    private async Task<ChannelSendResult> PostWebhookAsync(
        string webhookUrl,
        string text,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(webhookUrl, UriKind.Absolute, out Uri? uri)
            || uri.Scheme != Uri.UriSchemeHttps)
        {
            return new ChannelSendResult(false, "Slack Incoming Webhook URL must be an HTTPS URL.");
        }

        HttpClient client = httpClientFactory.CreateClient("slack-channel");
        using HttpRequestMessage req = new(HttpMethod.Post, uri);
        req.Content = new StringContent(JsonSerializer.Serialize(new { text }, JsonDefaults.Web), Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await client.SendAsync(req, cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode
            ? new ChannelSendResult(true, "Sent via Slack Incoming Webhook.")
            : new ChannelSendResult(false, $"Slack Webhook HTTP {(int)response.StatusCode}.");
    }

    private static string FormatText(OutboundNotificationMessage message)
    {
        string icon = message.Severity switch
        {
            "success" => ":white_check_mark: ",
            "error" => ":x: ",
            "warning" => ":warning: ",
            _ => string.Empty,
        };
        if (string.IsNullOrWhiteSpace(message.Title))
        {
            return message.Body;
        }

        return $"{icon}*{message.Title}*\n{message.Body}";
    }

    private static string? GetSecret(IReadOnlyDictionary<string, string> secrets, string key) =>
        secrets.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static string? GetOption(ChannelConfig channel, string key) =>
        channel.Options is not null
        && channel.Options.TryGetValue(key, out string? value)
        && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;
}
