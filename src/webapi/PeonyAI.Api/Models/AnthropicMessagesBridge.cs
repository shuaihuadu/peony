// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Models;

/// <summary>
/// 本地 Anthropic Messages 协议兼容桥接器：将 Claude Code 发出的 <c>/v1/messages</c> 请求（含工具调用与 SSE 流式响应）
/// 转换为统一的 <see cref="IChatClient"/> 调用，从而支持通过 OpenAI 或任意 OpenAI 兼容接口驱动 Claude Code。
/// </summary>
/// <param name="providerRepository">模型提供方配置仓储。</param>
/// <param name="chatClientFactory">统一对话客户端工厂。</param>
/// <param name="logger">日志记录器。</param>
public sealed partial class AnthropicMessagesBridge(
    IModelProviderRepository providerRepository,
    ChatClientFactory chatClientFactory,
    ILogger<AnthropicMessagesBridge> logger)
{
    /// <summary>
    /// 处理兼容 Anthropic Messages 协议的对话请求（支持流式 SSE 与非流式 JSON）。
    /// </summary>
    /// <param name="providerId">目标模型提供方标识。</param>
    /// <param name="httpContext">当前 HTTP 上下文。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>异步任务。</returns>
    public async Task HandleMessagesAsync(
        string providerId,
        HttpContext httpContext,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        IReadOnlyList<ModelProviderConfig> providers = await providerRepository.ListModelProvidersAsync(cancellationToken).ConfigureAwait(false);
        ModelProviderConfig? provider = providers.FirstOrDefault(p =>
            string.Equals(p.Id, providerId, StringComparison.OrdinalIgnoreCase));
        if (provider is null)
        {
            await WriteAnthropicErrorAsync(
                httpContext,
                StatusCodes.Status404NotFound,
                "not_found_error",
                $"Model provider '{providerId}' was not found.",
                cancellationToken).ConfigureAwait(false);
            return;
        }

        JsonDocument requestDoc;
        try
        {
            requestDoc = await JsonDocument.ParseAsync(httpContext.Request.Body, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            await WriteAnthropicErrorAsync(
                httpContext,
                StatusCodes.Status400BadRequest,
                "invalid_request_error",
                "Invalid JSON request body.",
                cancellationToken).ConfigureAwait(false);
            return;
        }

        using (requestDoc)
        {
            TranslatedRequest translated = TranslateRequest(requestDoc.RootElement, provider.DefaultModel);
            ModelProviderConfig effectiveProvider = provider;
            string effectiveModel = !string.IsNullOrWhiteSpace(translated.RequestedModel)
                ? translated.RequestedModel
                : provider.DefaultModel;

            if (AnthropicBridgeModelRoute.TryParse(translated.RequestedModel, out string routedProviderId, out string routedModelId))
            {
                ModelProviderConfig? routedProvider = providers.FirstOrDefault(p =>
                    string.Equals(p.Id, routedProviderId, StringComparison.OrdinalIgnoreCase));
                if (routedProvider is null)
                {
                    await WriteAnthropicErrorAsync(
                        httpContext,
                        StatusCodes.Status404NotFound,
                        "not_found_error",
                        $"Routed model provider '{routedProviderId}' was not found.",
                        cancellationToken).ConfigureAwait(false);
                    return;
                }

                effectiveProvider = routedProvider;
                effectiveModel = routedModelId;
            }

            try
            {
                using IChatClient chatClient = chatClientFactory.CreateClient(effectiveProvider, effectiveModel);
                if (translated.Stream)
                {
                    await WriteStreamingResponseAsync(httpContext, chatClient, translated, effectiveModel, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await WriteNonStreamingResponseAsync(httpContext, chatClient, translated, effectiveModel, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Request cancelled by client.
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "AnthropicMessagesBridge request failed for provider {ProviderId} (model={Model}, stream={Stream}, responseStarted={ResponseStarted}).",
                    effectiveProvider.Id,
                    effectiveModel,
                    translated.Stream,
                    httpContext.Response.HasStarted);

                if (!httpContext.Response.HasStarted)
                {
                    string safeMessage = ex is ArgumentException or InvalidOperationException
                        ? ex.Message
                        : "Upstream model provider request failed.";
                    await WriteAnthropicErrorAsync(
                        httpContext,
                        StatusCodes.Status502BadGateway,
                        "api_error",
                        safeMessage,
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    try
                    {
                        await WriteSseEventAsync(
                            httpContext.Response,
                            "error",
                            new
                            {
                                type = "error",
                                error = new
                                {
                                    type = "api_error",
                                    message = "Upstream model provider stream failed.",
                                },
                            },
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch
                    {
                        // Client connection already closed.
                    }
                }
            }
        }
    }

    /// <summary>
    /// 处理兼容 Anthropic <c>/v1/messages/count_tokens</c> 的估算请求。
    /// </summary>
    /// <param name="httpContext">当前 HTTP 上下文。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>异步任务。</returns>
    public static async Task HandleCountTokensAsync(HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        using StreamReader reader = new(httpContext.Request.Body, Encoding.UTF8);
        string body = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        int estimatedTokens = Math.Max(1, body.Length / 4);
        httpContext.Response.StatusCode = StatusCodes.Status200OK;
        await httpContext.Response.WriteAsJsonAsync(new { input_tokens = estimatedTokens }, JsonDefaults.Web, cancellationToken).ConfigureAwait(false);
    }
}
