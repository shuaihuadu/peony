// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Models;

public sealed partial class AnthropicMessagesBridge
{
    private static async Task WriteNonStreamingResponseAsync(
        HttpContext httpContext,
        IChatClient chatClient,
        TranslatedRequest translated,
        string modelId,
        CancellationToken cancellationToken)
    {
        ChatResponse response = await chatClient.GetResponseAsync(translated.Messages, translated.Options, cancellationToken).ConfigureAwait(false);
        List<object> contentBlocks = [];
        bool hasToolUse = false;

        foreach (ChatMessage message in response.Messages)
        {
            foreach (AIContent content in message.Contents)
            {
                if (content is TextContent textContent && !string.IsNullOrEmpty(textContent.Text))
                {
                    contentBlocks.Add(new { type = "text", text = textContent.Text });
                }
                else if (content is FunctionCallContent callContent)
                {
                    hasToolUse = true;
                    string callId = string.IsNullOrWhiteSpace(callContent.CallId)
                        ? $"toolu_{Guid.CreateVersion7():N}"
                        : callContent.CallId;
                    contentBlocks.Add(new
                    {
                        type = "tool_use",
                        id = callId,
                        name = callContent.Name,
                        input = callContent.Arguments ?? new Dictionary<string, object?>(),
                    });
                }
            }
        }

        if (contentBlocks.Count == 0 && !string.IsNullOrEmpty(response.Text))
        {
            contentBlocks.Add(new { type = "text", text = response.Text });
        }

        string stopReason = ResolveStopReason(response.FinishReason, hasToolUse);
        long inputTokens = response.Usage?.InputTokenCount ?? 0;
        long outputTokens = response.Usage?.OutputTokenCount ?? 0;

        object payload = new
        {
            id = $"msg_{Guid.CreateVersion7():N}",
            type = "message",
            role = "assistant",
            model = modelId,
            content = contentBlocks,
            stop_reason = stopReason,
            stop_sequence = (string?)null,
            usage = new
            {
                input_tokens = inputTokens,
                output_tokens = outputTokens,
            },
        };

        httpContext.Response.StatusCode = StatusCodes.Status200OK;
        await httpContext.Response.WriteAsJsonAsync(payload, JsonDefaults.Web, cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteStreamingResponseAsync(
        HttpContext httpContext,
        IChatClient chatClient,
        TranslatedRequest translated,
        string modelId,
        CancellationToken cancellationToken)
    {
        // Pull the first chunk BEFORE committing HTTP 200 SSE headers + `message_start`.
        // If the upstream provider rejects the request (e.g., HTTP 400/401/429/500),
        // `Response.HasStarted` stays false and HandleMessagesAsync returns a proper
        // Anthropic JSON error instead of truncating an HTTP 200 SSE stream.
        await using IAsyncEnumerator<ChatResponseUpdate> enumerator = chatClient
            .GetStreamingResponseAsync(translated.Messages, translated.Options, cancellationToken)
            .GetAsyncEnumerator(cancellationToken);
        bool hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);

        SseStreamWriter.PrepareHeaders(httpContext.Response);

        string messageId = $"msg_{Guid.CreateVersion7():N}";
        await WriteSseEventAsync(
            httpContext.Response,
            "message_start",
            new
            {
                type = "message_start",
                message = new
                {
                    id = messageId,
                    type = "message",
                    role = "assistant",
                    model = modelId,
                    content = Array.Empty<object>(),
                    stop_reason = (string?)null,
                    stop_sequence = (string?)null,
                    usage = new
                    {
                        input_tokens = 0,
                        output_tokens = 0,
                    },
                },
            },
            cancellationToken).ConfigureAwait(false);

        int nextBlockIndex = 0;
        int? openTextBlockIndex = null;
        bool hasToolUse = false;
        ChatFinishReason? finishReason = null;
        long inputTokens = 0;
        long outputTokens = 0;

        while (hasNext)
        {
            ChatResponseUpdate update = enumerator.Current;
            if (update.FinishReason is not null)
            {
                finishReason = update.FinishReason;
            }

            if (!string.IsNullOrEmpty(update.Text))
            {
                if (openTextBlockIndex is null)
                {
                    openTextBlockIndex = nextBlockIndex++;
                    await WriteSseEventAsync(
                        httpContext.Response,
                        "content_block_start",
                        new
                        {
                            type = "content_block_start",
                            index = openTextBlockIndex.Value,
                            content_block = new { type = "text", text = string.Empty },
                        },
                        cancellationToken).ConfigureAwait(false);
                }

                await WriteSseEventAsync(
                    httpContext.Response,
                    "content_block_delta",
                    new
                    {
                        type = "content_block_delta",
                        index = openTextBlockIndex.Value,
                        delta = new { type = "text_delta", text = update.Text },
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            foreach (AIContent content in update.Contents)
            {
                if (content is UsageContent usageContent)
                {
                    inputTokens = usageContent.Details.InputTokenCount ?? inputTokens;
                    outputTokens = usageContent.Details.OutputTokenCount ?? outputTokens;
                }
                else if (content is FunctionCallContent callContent)
                {
                    if (openTextBlockIndex is not null)
                    {
                        await WriteSseEventAsync(
                            httpContext.Response,
                            "content_block_stop",
                            new { type = "content_block_stop", index = openTextBlockIndex.Value },
                            cancellationToken).ConfigureAwait(false);
                        openTextBlockIndex = null;
                    }

                    hasToolUse = true;
                    int toolIndex = nextBlockIndex++;
                    string callId = string.IsNullOrWhiteSpace(callContent.CallId)
                        ? $"toolu_{Guid.CreateVersion7():N}"
                        : callContent.CallId;

                    await WriteSseEventAsync(
                        httpContext.Response,
                        "content_block_start",
                        new
                        {
                            type = "content_block_start",
                            index = toolIndex,
                            content_block = new
                            {
                                type = "tool_use",
                                id = callId,
                                name = callContent.Name,
                                input = new Dictionary<string, object?>(),
                            },
                        },
                        cancellationToken).ConfigureAwait(false);

                    string argsJson = callContent.Arguments is not null
                        ? JsonSerializer.Serialize(callContent.Arguments, JsonDefaults.Web)
                        : "{}";
                    await WriteSseEventAsync(
                        httpContext.Response,
                        "content_block_delta",
                        new
                        {
                            type = "content_block_delta",
                            index = toolIndex,
                            delta = new
                            {
                                type = "input_json_delta",
                                partial_json = argsJson,
                            },
                        },
                        cancellationToken).ConfigureAwait(false);

                    await WriteSseEventAsync(
                        httpContext.Response,
                        "content_block_stop",
                        new { type = "content_block_stop", index = toolIndex },
                        cancellationToken).ConfigureAwait(false);
                }
            }

            hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
        }

        if (openTextBlockIndex is not null)
        {
            await WriteSseEventAsync(
                httpContext.Response,
                "content_block_stop",
                new { type = "content_block_stop", index = openTextBlockIndex.Value },
                cancellationToken).ConfigureAwait(false);
        }

        string stopReason = ResolveStopReason(finishReason, hasToolUse);
        await WriteSseEventAsync(
            httpContext.Response,
            "message_delta",
            new
            {
                type = "message_delta",
                delta = new
                {
                    stop_reason = stopReason,
                    stop_sequence = (string?)null,
                },
                usage = new
                {
                    input_tokens = inputTokens,
                    output_tokens = outputTokens,
                },
            },
            cancellationToken).ConfigureAwait(false);

        await WriteSseEventAsync(
            httpContext.Response,
            "message_stop",
            new { type = "message_stop" },
            cancellationToken).ConfigureAwait(false);
    }

    private static Task WriteSseEventAsync(
        HttpResponse response,
        string eventName,
        object payload,
        CancellationToken cancellationToken)
    {
        return SseStreamWriter.WriteJsonEventAsync(response, eventName, payload, cancellationToken);
    }

    private static async Task WriteAnthropicErrorAsync(
        HttpContext httpContext,
        int statusCode,
        string errorType,
        string message,
        CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(
            new
            {
                type = "error",
                error = new
                {
                    type = errorType,
                    message,
                },
            },
            JsonDefaults.Web,
            cancellationToken).ConfigureAwait(false);
    }

    private static string ResolveStopReason(ChatFinishReason? finishReason, bool hasToolUse)
    {
        if (hasToolUse || finishReason == ChatFinishReason.ToolCalls)
        {
            return "tool_use";
        }

        if (finishReason == ChatFinishReason.Length)
        {
            return "max_tokens";
        }

        return "end_turn";
    }
}
