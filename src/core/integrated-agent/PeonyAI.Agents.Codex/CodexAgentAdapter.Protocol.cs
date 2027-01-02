// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Agents.Codex;

public sealed partial class CodexAgentAdapter
{
    private static List<AgentReasoningEffort>? ParseSupportedEfforts(JsonElement item)
    {
        if (!item.TryGetProperty("supportedReasoningEfforts", out JsonElement prop) || prop.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        List<AgentReasoningEffort> efforts = [];
        foreach (JsonElement entry in prop.EnumerateArray())
        {
            string? raw = entry.ValueKind == JsonValueKind.String
                ? entry.GetString()
                : entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("reasoningEffort", out JsonElement effortProp) && effortProp.ValueKind == JsonValueKind.String
                    ? effortProp.GetString()
                    : null;
            if (ParseReasoningEffort(raw) is AgentReasoningEffort parsed && !efforts.Contains(parsed))
            {
                efforts.Add(parsed);
            }
        }

        return efforts;
    }

    private static AgentReasoningEffort? ParseReasoningEffort(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "none" or "off" => AgentReasoningEffort.None,
            "minimal" or "low" => AgentReasoningEffort.Low,
            "medium" => AgentReasoningEffort.Medium,
            "high" => AgentReasoningEffort.High,
            "xhigh" or "max" => AgentReasoningEffort.ExtraHigh,
            _ => null,
        };

    private static string? MapReasoningEffort(AgentReasoningEffort? effort) =>
        effort switch
        {
            AgentReasoningEffort.None => "none",
            AgentReasoningEffort.Low => "low",
            AgentReasoningEffort.Medium => "medium",
            AgentReasoningEffort.High => "high",
            AgentReasoningEffort.ExtraHigh => "xhigh",
            _ => null,
        };

    /// <summary>
    /// 解析 <c>codex app-server</c> 的单行 JSON-RPC 2.0 消息，提取统一事件、线程标识与服务端审批请求。
    /// </summary>
    /// <param name="line">JSON-RPC 单行文本。</param>
    /// <returns>解析后的结构化帧。</returns>
    public static CodexAppServerFrame ParseAppServerMessage(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return new CodexAppServerFrame([], null, null);
        }

        List<AgentRunEvent> events = [];
        string? threadId = null;
        CodexApprovalPrompt? approval = null;

        try
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement root = doc.RootElement;

            if (root.TryGetProperty("result", out JsonElement resultProp)
                && resultProp.TryGetProperty("thread", out JsonElement threadObj)
                && threadObj.TryGetProperty("id", out JsonElement tidProp))
            {
                threadId = tidProp.GetString();
                if (!string.IsNullOrWhiteSpace(threadId))
                {
                    events.Add(new SessionBoundEvent(threadId));
                }

                string? resolvedModel = ReadString(resultProp, "model") ?? ReadString(threadObj, "model");
                return new CodexAppServerFrame(events, threadId, null) { ModelId = resolvedModel };
            }

            if (root.TryGetProperty("error", out JsonElement errProp))
            {
                string message = errProp.TryGetProperty("message", out JsonElement msgProp)
                    ? msgProp.GetString() ?? "Codex JSON-RPC error."
                    : "Codex JSON-RPC error.";
                events.Add(new RunFailedEvent("codex_rpc_error", message));
                return new CodexAppServerFrame(events, null, null);
            }

            string? method = root.TryGetProperty("method", out JsonElement methodProp) ? methodProp.GetString() : null;
            bool hasParams = root.TryGetProperty("params", out JsonElement paramsProp);

            if (string.Equals(method, "thread/started", StringComparison.Ordinal) && hasParams)
            {
                if (paramsProp.TryGetProperty("thread", out JsonElement th) && th.TryGetProperty("id", out JsonElement idEl))
                {
                    threadId = idEl.GetString();
                }
                else if (paramsProp.TryGetProperty("threadId", out JsonElement idEl2))
                {
                    threadId = idEl2.GetString();
                }

                if (!string.IsNullOrWhiteSpace(threadId))
                {
                    events.Add(new SessionBoundEvent(threadId));
                }
            }
            else if (string.Equals(method, "item/agentMessage/delta", StringComparison.Ordinal)
                && hasParams
                && paramsProp.TryGetProperty("delta", out JsonElement deltaProp))
            {
                string? delta = deltaProp.GetString();
                if (!string.IsNullOrEmpty(delta))
                {
                    events.Add(new TextDeltaEvent(delta));
                }
            }
            else if (method is "item/started" or "item/completed"
                && hasParams
                && paramsProp.TryGetProperty("item", out JsonElement itemProp))
            {
                string? itemType = itemProp.TryGetProperty("type", out JsonElement it) ? it.GetString() : null;
                if (itemType is "commandExecution" or "fileChange")
                {
                    bool finished = method == "item/completed";
                    string? itemId = ReadString(itemProp, "id");
                    string? status = ReadString(itemProp, "status");
                    int? exitCode = itemProp.TryGetProperty("exitCode", out JsonElement exitCodeValue) && exitCodeValue.ValueKind == JsonValueKind.Number
                        && exitCodeValue.TryGetInt32(out int code) ? code : null;
                    string? toolStatus = !finished ? "in_progress" : status switch
                    {
                        "completed" => exitCode is null or 0 ? "completed" : "failed",
                        "failed" or "declined" => "failed",
                        _ => null,
                    };
                    string title = itemType == "commandExecution" ? "Codex 命令执行" : "Codex 文件改动";
                    events.Add(new StepUpdatedEvent($"codex-tool-{itemId ?? itemType}", title, exitCode is null ? null : $"Exit code: {exitCode}", finished)
                    {
                        ToolStatus = string.IsNullOrWhiteSpace(itemId) ? null : toolStatus,
                    });
                }
            }
            else if (string.Equals(method, "thread/tokenUsage/updated", StringComparison.Ordinal) && hasParams)
            {
                CodexTokenUsageSnapshot? tokenUsage = TryExtractTokenUsage(paramsProp);
                if (tokenUsage is not null)
                {
                    return new CodexAppServerFrame(events, threadId, approval) { TokenUsage = tokenUsage };
                }
            }
            else if (string.Equals(method, "turn/completed", StringComparison.Ordinal))
            {
                JsonElement turn = hasParams && paramsProp.TryGetProperty("turn", out JsonElement turnProp) ? turnProp : paramsProp;
                string? status = ReadString(turn, "status");
                CodexTokenUsageSnapshot? tokenUsage = hasParams ? TryExtractTokenUsage(turn) ?? TryExtractTokenUsage(paramsProp) : null;
                if (status is "failed" or "interrupted")
                {
                    events.Add(new RunFailedEvent(status == "interrupted" ? "cancelled" : "codex_turn_failed", "Codex did not complete the run."));
                }
                else
                {
                    RunUsageAccumulator turnUsage = new();
                    if (tokenUsage is not null)
                    {
                        turnUsage.SetTurnTotal(null, tokenUsage.InputTokens, tokenUsage.OutputTokens, tokenUsage.CachedInputTokens, tokenUsage.TotalTokens);
                    }

                    events.Add(turnUsage.BuildCompletedEvent("Completed"));
                }

                return new CodexAppServerFrame(events, threadId, approval) { TokenUsage = tokenUsage };
            }
            else if ((string.Equals(method, "item/commandExecution/requestApproval", StringComparison.Ordinal)
                || string.Equals(method, "item/fileChange/requestApproval", StringComparison.Ordinal))
                && root.TryGetProperty("id", out JsonElement reqIdProp))
            {
                object rpcId = reqIdProp.ValueKind == JsonValueKind.Number
                    ? reqIdProp.GetInt64()
                    : (object)(reqIdProp.GetString() ?? "0");
                string title = string.Equals(method, "item/fileChange/requestApproval", StringComparison.Ordinal)
                    ? "需要确认：Codex 修改文件"
                    : "需要确认：Codex 执行命令";
                string preview = hasParams ? paramsProp.GetRawText() : method ?? string.Empty;
                approval = new CodexApprovalPrompt(rpcId, title, preview);
            }
        }
        catch (JsonException)
        {
            // Ignore non-JSON log lines.
        }

        return new CodexAppServerFrame(events, threadId, approval);
    }

    /// <summary>
    /// 解析 Codex <c>exec --json</c> 输出的单行 JSONL 事件并映射为统一事件。
    /// </summary>
    /// <param name="line">标准输出单行文本。</param>
    /// <returns>映射后的事件集合。</returns>
    public static IReadOnlyList<AgentRunEvent> ParseJsonlLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return [];
        }

        List<AgentRunEvent> events = [];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement root = doc.RootElement;
            string? type = root.TryGetProperty("type", out JsonElement typeProp) ? typeProp.GetString() : null;

            if (string.Equals(type, "thread.started", StringComparison.Ordinal)
                && root.TryGetProperty("thread_id", out JsonElement threadProp))
            {
                string? threadId = threadProp.GetString();
                if (!string.IsNullOrWhiteSpace(threadId))
                {
                    events.Add(new SessionBoundEvent(threadId));
                }
            }
            else if (string.Equals(type, "item.completed", StringComparison.Ordinal)
                && root.TryGetProperty("item", out JsonElement itemProp))
            {
                string? itemType = itemProp.TryGetProperty("type", out JsonElement it) ? it.GetString() : null;
                if (string.Equals(itemType, "agent_message", StringComparison.Ordinal)
                    && itemProp.TryGetProperty("text", out JsonElement textProp))
                {
                    string? text = textProp.GetString();
                    if (!string.IsNullOrEmpty(text))
                    {
                        events.Add(new TextDeltaEvent(text));
                    }
                }
                else if (string.Equals(itemType, "command_execution", StringComparison.Ordinal))
                {
                    string cmd = itemProp.TryGetProperty("command", out JsonElement cmdProp) ? cmdProp.GetString() ?? "command" : "command";
                    events.Add(new StepUpdatedEvent("codex-cmd", $"已执行命令：{cmd}", null, true));
                }
            }
            else if (string.Equals(type, "turn.completed", StringComparison.Ordinal))
            {
                RunUsageAccumulator usage = new();
                CodexTokenUsageSnapshot? snapshot = TryExtractTokenUsage(root);
                if (snapshot is not null)
                {
                    usage.SetTurnTotal(null, snapshot.InputTokens, snapshot.OutputTokens, snapshot.CachedInputTokens, snapshot.TotalTokens);
                }

                events.Add(usage.BuildCompletedEvent("Completed"));
            }
            else if (string.Equals(type, "error", StringComparison.Ordinal))
            {
                string msg = root.TryGetProperty("message", out JsonElement msgProp) ? msgProp.GetString() ?? "Codex error." : "Codex error.";
                events.Add(new RunFailedEvent("codex_error", msg));
            }
        }
        catch (JsonException)
        {
            events.Add(new TextDeltaEvent(line + "\n"));
        }

        return events;
    }

    private static CodexTokenUsageSnapshot? TryExtractTokenUsage(JsonElement container)
    {
        if (container.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        JsonElement target = container;
        if (container.TryGetProperty("tokenUsage", out JsonElement tokenUsageProp) && tokenUsageProp.ValueKind == JsonValueKind.Object)
        {
            target = tokenUsageProp.TryGetProperty("last", out JsonElement lastProp) && lastProp.ValueKind == JsonValueKind.Object
                ? lastProp
                : tokenUsageProp.TryGetProperty("total", out JsonElement totalProp) && totalProp.ValueKind == JsonValueKind.Object
                    ? totalProp
                    : tokenUsageProp;
        }
        else if (container.TryGetProperty("usage", out JsonElement usageProp) && usageProp.ValueKind == JsonValueKind.Object)
        {
            target = usageProp;
        }

        long? input = ReadInt64(target, "inputTokens") ?? ReadInt64(target, "input_tokens");
        long? output = ReadInt64(target, "outputTokens") ?? ReadInt64(target, "output_tokens");
        long? cached = ReadInt64(target, "cachedInputTokens") ?? ReadInt64(target, "cached_input_tokens");
        long? total = ReadInt64(target, "totalTokens") ?? ReadInt64(target, "total_tokens");

        return input is null && output is null && cached is null && total is null
            ? null
            : new CodexTokenUsageSnapshot(input, output, cached, total);
    }

    private static long? ReadInt64(JsonElement obj, string propertyName) =>
        obj.TryGetProperty(propertyName, out JsonElement prop)
        && prop.ValueKind == JsonValueKind.Number
        && prop.TryGetInt64(out long value)
        && value >= 0
            ? value
            : null;

    private static string? ReadString(JsonElement source, string name) => source.ValueKind == JsonValueKind.Object
        && source.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
