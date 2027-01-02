// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 统一的单轮对话 Token 用量累加器，兼容“按次增量上报”与“整轮/快照覆盖上报”两类智能体运行时。
/// </summary>
public sealed class RunUsageAccumulator
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _models = new(StringComparer.Ordinal);
    private bool _hasUsage;
    private long? _inputTokens;
    private long? _outputTokens;
    private long? _cachedInputTokens;
    private long? _totalTokens;

    /// <summary>
    /// 单独记录运行时报告的模型标识（不含用量数值时也可调用）。
    /// </summary>
    /// <param name="modelId">模型标识。</param>
    public void RecordModel(string? modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return;
        }

        lock (this._gate)
        {
            this._models.Add(modelId.Trim());
        }
    }

    /// <summary>
    /// 累加单次模型调用的 Token 用量；适用于一轮内可能多次调用模型的运行时（如内置 Peony Agent、GitHub Copilot）。
    /// </summary>
    /// <param name="modelId">本次调用的模型标识。</param>
    /// <param name="inputTokens">本次输入 Token 数（含缓存命中输入）。</param>
    /// <param name="outputTokens">本次输出 Token 数。</param>
    /// <param name="cachedInputTokens">本次输入中命中缓存的 Token 数。</param>
    /// <param name="totalTokens">本次总 Token 数；为空时自动由输入与输出推导。</param>
    public void AddCall(
        string? modelId = null,
        long? inputTokens = null,
        long? outputTokens = null,
        long? cachedInputTokens = null,
        long? totalTokens = null)
    {
        long? resolvedTotal = ResolveTotal(totalTokens, inputTokens, outputTokens);
        lock (this._gate)
        {
            if (!string.IsNullOrWhiteSpace(modelId))
            {
                this._models.Add(modelId.Trim());
            }

            if (inputTokens is null && outputTokens is null && cachedInputTokens is null && resolvedTotal is null)
            {
                return;
            }

            if (!this._hasUsage)
            {
                this._hasUsage = true;
                this._inputTokens = NormalizeNonNegative(inputTokens);
                this._outputTokens = NormalizeNonNegative(outputTokens);
                this._cachedInputTokens = NormalizeNonNegative(cachedInputTokens);
                this._totalTokens = resolvedTotal;
                return;
            }

            this._inputTokens = AddOptional(this._inputTokens, NormalizeNonNegative(inputTokens));
            this._outputTokens = AddOptional(this._outputTokens, NormalizeNonNegative(outputTokens));
            this._cachedInputTokens = AddOptional(this._cachedInputTokens, NormalizeNonNegative(cachedInputTokens));
            this._totalTokens = AddStrict(this._totalTokens, resolvedTotal);
        }
    }

    /// <summary>
    /// 以整轮汇总或最新累计快照覆盖当前回合用量；适用于结束时上报总量或持续推送累计值的运行时（如 Claude Code、Codex、ACP）。
    /// </summary>
    /// <param name="modelId">本轮实际使用的模型标识。</param>
    /// <param name="inputTokens">整轮输入 Token 总数（含缓存命中输入）。</param>
    /// <param name="outputTokens">整轮输出 Token 总数。</param>
    /// <param name="cachedInputTokens">整轮命中缓存的输入 Token 数。</param>
    /// <param name="totalTokens">整轮总 Token 数；为空时自动由输入与输出推导。</param>
    public void SetTurnTotal(
        string? modelId = null,
        long? inputTokens = null,
        long? outputTokens = null,
        long? cachedInputTokens = null,
        long? totalTokens = null)
    {
        long? resolvedTotal = ResolveTotal(totalTokens, inputTokens, outputTokens);
        lock (this._gate)
        {
            if (!string.IsNullOrWhiteSpace(modelId))
            {
                this._models.Add(modelId.Trim());
            }

            if (inputTokens is null && outputTokens is null && cachedInputTokens is null && resolvedTotal is null)
            {
                return;
            }

            this._hasUsage = true;
            this._inputTokens = NormalizeNonNegative(inputTokens);
            this._outputTokens = NormalizeNonNegative(outputTokens);
            this._cachedInputTokens = NormalizeNonNegative(cachedInputTokens);
            this._totalTokens = resolvedTotal;
        }
    }

    /// <summary>
    /// 构造包含统一模型与 Token 用量信息的 <see cref="RunCompletedEvent"/>。
    /// </summary>
    /// <param name="summary">完成摘要文本。</param>
    /// <param name="fallbackModelId">当运行时未显式上报模型时使用的兜底模型标识。</param>
    /// <returns>标准化的完成事件。</returns>
    public RunCompletedEvent BuildCompletedEvent(string? summary = "Completed", string? fallbackModelId = null)
    {
        lock (this._gate)
        {
            string? resolvedModel = this._models.Count > 0
                ? string.Join(", ", this._models.Order(StringComparer.Ordinal))
                : !string.IsNullOrWhiteSpace(fallbackModelId)
                    ? fallbackModelId.Trim()
                    : null;

            long? total = this._hasUsage
                ? this._totalTokens ?? SumNonNegative(this._inputTokens, this._outputTokens)
                : null;

            return new RunCompletedEvent(summary)
            {
                ModelId = resolvedModel,
                InputTokenCount = this._hasUsage ? this._inputTokens : null,
                OutputTokenCount = this._hasUsage ? this._outputTokens : null,
                CachedInputTokenCount = this._hasUsage ? this._cachedInputTokens : null,
                TotalTokenCount = total,
            };
        }
    }

    private static long? NormalizeNonNegative(long? value) => value is >= 0 ? value : null;

    private static long? ResolveTotal(long? total, long? input, long? output) =>
        total is >= 0 ? total : SumNonNegative(NormalizeNonNegative(input), NormalizeNonNegative(output));

    private static long? SumNonNegative(long? first, long? second) =>
        first is >= 0 && second is >= 0 && first <= long.MaxValue - second
            ? first + second
            : null;

    private static long? AddOptional(long? current, long? next)
    {
        if (next is null)
        {
            return current;
        }

        if (current is null)
        {
            return next;
        }

        return current <= long.MaxValue - next ? current + next : null;
    }

    private static long? AddStrict(long? current, long? next) =>
        current is >= 0 && next is >= 0 && current <= long.MaxValue - next
            ? current + next
            : null;
}
