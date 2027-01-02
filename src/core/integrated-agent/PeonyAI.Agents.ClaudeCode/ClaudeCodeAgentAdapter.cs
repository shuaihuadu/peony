// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Agents.ClaudeCode;

/// <summary>
/// Anthropic Claude Code 本机智能体运行时适配器，通过 `claude -p --output-format stream-json` 对接流式事件。
/// </summary>
/// <param name="processRunner">外部进程运行器。</param>
public sealed class ClaudeCodeAgentAdapter(IExternalProcessRunner processRunner) : IAgentAdapter, IRuntimeModelCatalogProvider
{
    private static readonly AgentDescriptor descriptorInstance = new(
        "claude-code",
        "Claude Code",
        "Anthropic Claude Code 本机运行时",
        AgentOrigin.External,
        "#c26d43",
        new AgentCapabilities(true, true, true, false));

    /// <inheritdoc />
    public AgentDescriptor Descriptor => descriptorInstance;

    /// <inheritdoc />
    public AgentModelSelectionPolicy ModelSelectionPolicy => AgentModelSelectionPolicy.RuntimeOrPeony;

    private static readonly AgentReasoningEffort[] defaultClaudeEfforts =
    [
        AgentReasoningEffort.Low,
        AgentReasoningEffort.Medium,
        AgentReasoningEffort.High,
        AgentReasoningEffort.ExtraHigh,
    ];

    private static readonly IReadOnlyList<AgentRuntimeModelInfo> fallbackRuntimeModels =
    [
        new("sonnet", "Claude Sonnet", "Claude Code", defaultClaudeEfforts),
        new("opus", "Claude Opus", "Claude Code", defaultClaudeEfforts),
        new("haiku", "Claude Haiku", "Claude Code", defaultClaudeEfforts),
    ];

    /// <inheritdoc />
    public IReadOnlyList<AgentReasoningEffort> DefaultReasoningEfforts => defaultClaudeEfforts;

    /// <inheritdoc />
    public IReadOnlyList<string> SupportedModelRoles =>
        [AgentModelRoles.Auxiliary, AgentModelRoles.Subagent];

    /// <inheritdoc />
    public Task<IReadOnlyList<AgentRuntimeModelInfo>> ListRuntimeModelsAsync(CancellationToken cancellationToken = default)
    {
        string settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".claude",
            "settings.json");
        if (File.Exists(settingsPath))
        {
            string json = File.ReadAllText(settingsPath);
            IReadOnlyList<AgentRuntimeModelInfo> parsed = ParseSettingsModels(json);
            if (parsed.Count > 0)
            {
                return Task.FromResult(parsed);
            }
        }

        // 未在 ~/.claude/settings.json 显式配置模型时，提供 Claude Code 官方内置别名（sonnet/opus/haiku）供直接切换。
        return Task.FromResult(fallbackRuntimeModels);
    }

    /// <summary>
    /// 从本机 <c>~/.claude/settings.json</c> 文本中提取已配置的 Claude Code 自有模型列表。
    /// </summary>
    /// <param name="json">配置文件 JSON 文本。</param>
    /// <returns>去重后的运行时自有模型列表。</returns>
    public static IReadOnlyList<AgentRuntimeModelInfo> ParseSettingsModels(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        List<AgentRuntimeModelInfo> models = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        AgentReasoningEffort[] claudeEfforts =
        [
            AgentReasoningEffort.Low,
            AgentReasoningEffort.Medium,
            AgentReasoningEffort.High,
            AgentReasoningEffort.ExtraHigh,
        ];

        void AddModel(string? id, string? description = null)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }

            string trimmed = id.Trim();
            if (seen.Add(trimmed))
            {
                models.Add(new AgentRuntimeModelInfo(trimmed, trimmed, description, claudeEfforts));
            }
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            if (root.TryGetProperty("model", out JsonElement modelProp) && modelProp.ValueKind == JsonValueKind.String)
            {
                AddModel(modelProp.GetString(), "Claude Code default");
            }

            if (root.TryGetProperty("env", out JsonElement envProp) && envProp.ValueKind == JsonValueKind.Object)
            {
                string[] keys =
                [
                    "ANTHROPIC_MODEL",
                    "ANTHROPIC_DEFAULT_OPUS_MODEL",
                    "ANTHROPIC_DEFAULT_SONNET_MODEL",
                    "ANTHROPIC_DEFAULT_HAIKU_MODEL",
                ];
                foreach (string key in keys)
                {
                    if (envProp.TryGetProperty(key, out JsonElement valProp) && valProp.ValueKind == JsonValueKind.String)
                    {
                        AddModel(valProp.GetString(), "Claude Code");
                    }
                }
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return models;
    }

    /// <inheritdoc />
    public Task<AgentAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        return processRunner.ProbeAsync(
            "claude",
            "--version",
            "Install Claude Code CLI (`claude`) to enable this runtime.",
            cancellationToken);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AgentRunEvent> RunAsync(
        AgentRunRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        AgentAvailability availability = await this.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.IsAvailable)
        {
            yield return new RunFailedEvent("runtime_unavailable", availability.Message ?? "Claude Code CLI is not installed.");
            yield break;
        }

        IReadOnlyList<string> args = BuildArguments(request);
        IReadOnlyDictionary<string, string>? environment = BuildProcessEnvironment(request);

        yield return new StepUpdatedEvent("claude-start", "已启动本机 Claude Code", $"Working directory: {request.FolderPath}", true);

        StringBuilder stderr = new();
        bool emittedTerminal = false;

        await foreach (string line in processRunner.StreamLinesAsync(
            "claude",
            args,
            request.FolderPath,
            stderr,
            environment,
            cancellationToken).ConfigureAwait(false))
        {
            foreach (AgentRunEvent mapped in ParseStreamJsonLine(line))
            {
                if (mapped is RunCompletedEvent or RunFailedEvent)
                {
                    emittedTerminal = true;
                }

                yield return mapped;
            }
        }

        if (!emittedTerminal)
        {
            if (stderr.Length > 0)
            {
                yield return new RunFailedEvent("claude_cli_error", stderr.ToString().Trim());
            }
            else
            {
                yield return new RunCompletedEvent("Completed");
            }
        }
    }

    /// <summary>
    /// 构造调用本机 `claude` CLI 的命令行参数列表。
    /// </summary>
    /// <param name="request">任务执行请求。</param>
    /// <returns>命令行参数列表。</returns>
    public static IReadOnlyList<string> BuildArguments(AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<string> args = ["-p", request.Prompt, "--verbose", "--output-format", "stream-json"];
        if (!string.IsNullOrWhiteSpace(request.ModelId))
        {
            args.Add("--model");
            args.Add(request.ModelId.Trim());
        }

        if (!string.IsNullOrWhiteSpace(request.ExternalSessionId))
        {
            args.Add("--resume");
            args.Add(request.ExternalSessionId);
        }

        if (request.ExecutionMode == AgentExecutionMode.PlanOnly)
        {
            args.Add("--permission-mode");
            args.Add("plan");
        }
        else if (request.ExecutionMode == AgentExecutionMode.AutoHandle)
        {
            args.Add("--permission-mode");
            args.Add("bypassPermissions");
        }

        if (BuildSettingsOverrideJson(request.EnvironmentVariables, request.ReasoningEffort) is { Length: > 0 } settingsJson)
        {
            args.Add("--settings");
            args.Add(settingsJson);
        }

        return args;
    }

    /// <summary>
    /// 构造传给 <c>claude</c> 子进程的环境变量（通过 <c>CLAUDE_CODE_EFFORT_LEVEL</c> 兼容各版本 CLI 的推理深度设置）。
    /// </summary>
    /// <param name="request">任务执行请求。</param>
    /// <returns>合并后的环境变量字典；无需额外设置时返回原环境变量。</returns>
    public static IReadOnlyDictionary<string, string>? BuildProcessEnvironment(AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? effort = MapReasoningEffort(request.ReasoningEffort);
        if (effort is null)
        {
            return request.EnvironmentVariables;
        }

        Dictionary<string, string> env = request.EnvironmentVariables is not null
            ? new Dictionary<string, string>(request.EnvironmentVariables, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        env["CLAUDE_CODE_EFFORT_LEVEL"] = effort;
        return env;
    }

    private static string? BuildSettingsOverrideJson(
        IReadOnlyDictionary<string, string>? environmentVariables,
        AgentReasoningEffort? reasoningEffort)
    {
        bool hasBridge = environmentVariables is not null
            && environmentVariables.TryGetValue("ANTHROPIC_BASE_URL", out string? baseUrl)
            && !string.IsNullOrWhiteSpace(baseUrl);
        string? effort = MapReasoningEffort(reasoningEffort);
        if (!hasBridge && effort is null)
        {
            return null;
        }

        // 只将非敏感的路由与推理深度覆盖项写入 --settings，密钥继续仅通过进程环境变量传递，避免出现在命令行参数中。
        Dictionary<string, string> envOverrides = new(StringComparer.Ordinal);
        if (hasBridge)
        {
            envOverrides["CLAUDE_CODE_USE_FOUNDRY"] = "0";
            envOverrides["CLAUDE_CODE_USE_BEDROCK"] = "0";
            envOverrides["CLAUDE_CODE_USE_VERTEX"] = "0";
            envOverrides["ANTHROPIC_FOUNDRY_RESOURCE"] = string.Empty;
            envOverrides["ANTHROPIC_BASE_URL"] = environmentVariables!["ANTHROPIC_BASE_URL"];

            string[] modelKeys =
            [
                "ANTHROPIC_MODEL",
                "ANTHROPIC_SMALL_FAST_MODEL",
                "ANTHROPIC_DEFAULT_HAIKU_MODEL",
                "ANTHROPIC_DEFAULT_SONNET_MODEL",
                "ANTHROPIC_DEFAULT_OPUS_MODEL",
                "CLAUDE_CODE_SUBAGENT_MODEL",
            ];
            foreach (string key in modelKeys)
            {
                if (environmentVariables.TryGetValue(key, out string? modelValue)
                    && !string.IsNullOrWhiteSpace(modelValue))
                {
                    envOverrides[key] = modelValue;
                }
            }
        }

        if (effort is not null)
        {
            envOverrides["CLAUDE_CODE_EFFORT_LEVEL"] = effort;
        }

        return JsonSerializer.Serialize(new { env = envOverrides });
    }

    private static string? MapReasoningEffort(AgentReasoningEffort? effort) =>
        effort switch
        {
            AgentReasoningEffort.None => "low",
            AgentReasoningEffort.Low => "low",
            AgentReasoningEffort.Medium => "medium",
            AgentReasoningEffort.High => "high",
            AgentReasoningEffort.ExtraHigh => "max",
            _ => null,
        };

    /// <summary>
    /// 解析 Claude Code `--output-format stream-json` 输出的单行 JSON 帧并映射为统一事件。
    /// </summary>
    /// <param name="line">标准输出单行文本。</param>
    /// <returns>映射后的事件集合。</returns>
    public static IReadOnlyList<AgentRunEvent> ParseStreamJsonLine(string line)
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

            if (root.TryGetProperty("session_id", out JsonElement sessionProp))
            {
                string? sessionId = sessionProp.GetString();
                if (!string.IsNullOrWhiteSpace(sessionId))
                {
                    events.Add(new SessionBoundEvent(sessionId));
                }
            }

            string? type = root.TryGetProperty("type", out JsonElement typeProp) ? typeProp.GetString() : null;
            if (string.Equals(type, "assistant", StringComparison.Ordinal)
                && root.TryGetProperty("message", out JsonElement messageProp)
                && messageProp.TryGetProperty("content", out JsonElement contentArray)
                && contentArray.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement block in contentArray.EnumerateArray())
                {
                    string? blockType = block.TryGetProperty("type", out JsonElement bt) ? bt.GetString() : null;
                    if (string.Equals(blockType, "text", StringComparison.Ordinal)
                        && block.TryGetProperty("text", out JsonElement textProp))
                    {
                        string? text = textProp.GetString();
                        if (!string.IsNullOrEmpty(text))
                        {
                            events.Add(new TextDeltaEvent(text));
                        }
                    }
                    else if (string.Equals(blockType, "tool_use", StringComparison.Ordinal))
                    {
                        string toolName = block.TryGetProperty("name", out JsonElement nameProp) ? nameProp.GetString() ?? "tool" : "tool";
                        events.Add(new StepUpdatedEvent($"tool-{toolName}", $"调用工具：{toolName}", null, true));
                    }
                }
            }
            else if (string.Equals(type, "result", StringComparison.Ordinal))
            {
                bool isError = root.TryGetProperty("is_error", out JsonElement errProp) && errProp.GetBoolean();
                string? resultText = root.TryGetProperty("result", out JsonElement resProp) ? resProp.GetString() : null;
                if (isError)
                {
                    events.Add(new RunFailedEvent("claude_result_error", resultText ?? "Claude Code execution failed."));
                }
                else
                {
                    events.Add(BuildCompletedEventFromResult(root, resultText));
                }
            }
        }
        catch (JsonException)
        {
            events.Add(new TextDeltaEvent(line + "\n"));
        }

        return events;
    }

    private static RunCompletedEvent BuildCompletedEventFromResult(JsonElement root, string? resultText)
    {
        RunUsageAccumulator usage = new();
        if (root.TryGetProperty("modelUsage", out JsonElement modelUsage) && modelUsage.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty prop in modelUsage.EnumerateObject())
            {
                usage.RecordModel(prop.Name);
            }
        }

        if (root.TryGetProperty("usage", out JsonElement usageProp) && usageProp.ValueKind == JsonValueKind.Object)
        {
            long? rawInput = ReadInt64(usageProp, "input_tokens");
            long? cacheRead = ReadInt64(usageProp, "cache_read_input_tokens");
            long? cacheCreation = ReadInt64(usageProp, "cache_creation_input_tokens");
            long? output = ReadInt64(usageProp, "output_tokens");

            // Claude Code 的 input_tokens 不含 cache_read/cache_creation，统一归一化为总输入 Token 口径。
            long? totalInput = (rawInput, cacheRead, cacheCreation) switch
            {
                (null, null, null) => null,
                _ => (rawInput ?? 0) + (cacheRead ?? 0) + (cacheCreation ?? 0),
            };
            usage.SetTurnTotal(
                inputTokens: totalInput,
                outputTokens: output,
                cachedInputTokens: cacheRead);
        }

        return usage.BuildCompletedEvent(resultText ?? "Completed");
    }

    private static long? ReadInt64(JsonElement obj, string propertyName) =>
        obj.TryGetProperty(propertyName, out JsonElement prop)
        && prop.ValueKind == JsonValueKind.Number
        && prop.TryGetInt64(out long value)
        && value >= 0
            ? value
            : null;
}
