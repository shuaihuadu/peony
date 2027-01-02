// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

internal sealed class RunUsageChatClient(IChatClient innerClient, string selectedModel) : DelegatingChatClient(innerClient)
{
    private readonly RunUsageAccumulator _usage = new();
    private readonly Lock _gate = new();
    private bool _hasIncompleteCall;
    private int _calls;

    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ChatResponse response = await base.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        this.Record(response.ModelId, options?.ModelId, response.Usage);
        return response;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        string? reportedModel = null;
        long? total = null;
        long? input = null;
        long? output = null;
        long? cached = null;
        await foreach (ChatResponseUpdate update in base.GetStreamingResponseAsync(messages, options, cancellationToken).ConfigureAwait(false))
        {
            reportedModel = update.ModelId ?? reportedModel;
            foreach (UsageContent usage in update.Contents.OfType<UsageContent>())
            {
                total = MergeReading(total, usage.Details.TotalTokenCount);
                input = MergeReading(input, usage.Details.InputTokenCount);
                output = MergeReading(output, usage.Details.OutputTokenCount);
                cached = MergeReading(cached, usage.Details.CachedInputTokenCount);
            }

            yield return update;
        }

        this.Record(reportedModel, options?.ModelId, input, output, cached, total);
    }

    public RunCompletedEvent Complete()
    {
        lock (this._gate)
        {
            RunCompletedEvent completed = this._usage.BuildCompletedEvent("Completed", selectedModel);
            if (this._calls == 0 || this._hasIncompleteCall)
            {
                return completed with
                {
                    InputTokenCount = null,
                    OutputTokenCount = null,
                    CachedInputTokenCount = null,
                    TotalTokenCount = null,
                };
            }

            return completed;
        }
    }

    private void Record(string? reportedModel, string? requestedModel, UsageDetails? usage) =>
        this.Record(
            reportedModel,
            requestedModel,
            usage?.InputTokenCount,
            usage?.OutputTokenCount,
            usage?.CachedInputTokenCount,
            usage?.TotalTokenCount);

    private void Record(
        string? reportedModel,
        string? requestedModel,
        long? input,
        long? output,
        long? cached,
        long? total)
    {
        string model = !string.IsNullOrWhiteSpace(reportedModel) ? reportedModel : requestedModel ?? selectedModel;
        long? resolvedTotal = total is null ? Sum(input, output) : total >= 0 ? total : null;

        lock (this._gate)
        {
            this._calls++;
            this._usage.RecordModel(model);
            if (resolvedTotal is null)
            {
                this._hasIncompleteCall = true;
                return;
            }

            this._usage.AddCall(model, input, output, cached, resolvedTotal);
        }
    }

    private static long? MergeReading(long? current, long? next) => next is null || current == next
        ? current : current is null ? next : -1;

    private static long? Sum(long? first, long? second) => first is >= 0 && second is >= 0 && first <= long.MaxValue - second
        ? first + second : null;
}
