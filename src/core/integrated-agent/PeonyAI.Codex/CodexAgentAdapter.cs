// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Codex;

/// <summary>
/// OpenAI Codex 本机智能体运行时适配器，支持 <c>codex app-server</c>（JSON-RPC 2.0 双向流式与审批）以及 <c>codex exec --json</c> 事件解析。
/// </summary>
/// <param name="processRunner">外部进程运行器。</param>
/// <param name="jsonRpcClientFactory">Stdio JSON-RPC 客户端工厂。</param>
/// <param name="approvalPolicy">统一审批决策策略。</param>
public sealed class CodexAgentAdapter(
    IExternalProcessRunner processRunner,
    IStdioJsonRpcClientFactory jsonRpcClientFactory,
    IApprovalPolicy approvalPolicy) : IAgentAdapter, IRuntimeModelCatalogProvider
{
    private const string BaseUrlEnvVar = "PEONYAI_CODEX_BASE_URL";
    private const string ApiKeyEnvVar = "PEONYAI_CODEX_API_KEY";
    private const string WireApiEnvVar = "PEONYAI_CODEX_WIRE_API";
    private const string ModelEnvVar = "PEONYAI_CODEX_MODEL";

    private static readonly AgentDescriptor descriptorInstance = new(
        "codex",
        "Codex",
        "OpenAI Codex 本机运行时（支持双向审批）",
        AgentOrigin.External,
        "#2563eb",
        new AgentCapabilities(true, true, true, false));

    /// <inheritdoc />
    public AgentDescriptor Descriptor => descriptorInstance;

    /// <inheritdoc />
    public AgentModelSelectionPolicy ModelSelectionPolicy => AgentModelSelectionPolicy.RuntimeOrPeony;

    /// <inheritdoc />
    public IReadOnlyList<AgentReasoningEffort> DefaultReasoningEfforts =>
        [AgentReasoningEffort.Low, AgentReasoningEffort.Medium, AgentReasoningEffort.High, AgentReasoningEffort.ExtraHigh];

    /// <inheritdoc />
    public async Task<IReadOnlyList<AgentRuntimeModelInfo>> ListRuntimeModelsAsync(CancellationToken cancellationToken = default)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        IInteractiveProcessSession session = processRunner.StartInteractive(
            "codex",
            ["app-server"],
            Path.GetTempPath(),
            null,
            timeout.Token);

        IStdioJsonRpcClient rpcClient = jsonRpcClientFactory.Create(
            session,
            onNotification: static _ => { },
            onServerRequest: static _ => Task.CompletedTask);

        await using (rpcClient.ConfigureAwait(false))
        {
            rpcClient.StartReading(timeout.Token);
            _ = await rpcClient.SendRequestAsync(
                "initialize",
                new { clientInfo = new { name = "Peony", version = "0.1.0" } },
                timeout.Token).ConfigureAwait(false);
            JsonRpcMessage response = await rpcClient.SendRequestAsync(
                "model/list",
                new { },
                timeout.Token).ConfigureAwait(false);
            IReadOnlyList<AgentRuntimeModelInfo> rpcModels = response.Result is JsonElement result
                ? ParseModelListResult(result)
                : [];
            return MergeConfiguredModel(rpcModels, TryReadCodexConfigToml());
        }
    }

    private static string? TryReadCodexConfigToml()
    {
        try
        {
            string? codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
            string root = !string.IsNullOrWhiteSpace(codexHome)
                ? codexHome.Trim()
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            string configPath = Path.Combine(root, "config.toml");
            return File.Exists(configPath) ? File.ReadAllText(configPath) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 将本机 <c>~/.codex/config.toml</c> 中配置的默认模型与自定义提供方合并到 <c>model/list</c> 结果中，
    /// 解决未配置 <c>model_catalog_json</c> 时自定义 Azure/兼容模型未显示或未置顶的问题。
    /// </summary>
    /// <param name="rpcModels"><c>codex app-server</c> 返回的模型列表。</param>
    /// <param name="configToml"><c>config.toml</c> 文本内容。</param>
    /// <returns>合并并置顶默认模型后的列表。</returns>
    public static IReadOnlyList<AgentRuntimeModelInfo> MergeConfiguredModel(
        IReadOnlyList<AgentRuntimeModelInfo> rpcModels,
        string? configToml)
    {
        if (string.IsNullOrWhiteSpace(configToml))
        {
            return rpcModels;
        }

        string? configuredModel = null;
        string? configuredProvider = null;
        string? configuredEffort = null;
        string? providerDisplayName = null;
        string? currentSection = null;

        foreach (string rawLine in configToml.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentSection = line[1..^1].Trim();
                continue;
            }

            int eq = line.IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            string key = line[..eq].Trim();
            string val = UnquoteTomlString(line[(eq + 1)..]);
            if (currentSection is null)
            {
                if (string.Equals(key, "model", StringComparison.OrdinalIgnoreCase))
                {
                    configuredModel = val;
                }
                else if (string.Equals(key, "model_provider", StringComparison.OrdinalIgnoreCase))
                {
                    configuredProvider = val;
                }
                else if (string.Equals(key, "model_reasoning_effort", StringComparison.OrdinalIgnoreCase))
                {
                    configuredEffort = val;
                }
            }
            else if (!string.IsNullOrWhiteSpace(configuredProvider)
                && string.Equals(currentSection, $"model_providers.{configuredProvider}", StringComparison.OrdinalIgnoreCase)
                && string.Equals(key, "name", StringComparison.OrdinalIgnoreCase))
            {
                providerDisplayName = val;
            }
        }

        if (string.IsNullOrWhiteSpace(configuredModel))
        {
            return rpcModels;
        }

        List<AgentRuntimeModelInfo> merged = [.. rpcModels];
        int existingIndex = merged.FindIndex(m => string.Equals(m.Id, configuredModel, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
        {
            if (existingIndex > 0)
            {
                AgentRuntimeModelInfo existing = merged[existingIndex];
                merged.RemoveAt(existingIndex);
                merged.Insert(0, existing);
            }

            return merged;
        }

        bool isCustomProvider = !string.IsNullOrWhiteSpace(configuredProvider)
            && !string.Equals(configuredProvider, "openai", StringComparison.OrdinalIgnoreCase);
        string display = !string.IsNullOrWhiteSpace(providerDisplayName)
            ? $"{providerDisplayName} - {configuredModel}"
            : isCustomProvider
                ? $"{configuredProvider} - {configuredModel}"
                : configuredModel;
        AgentRuntimeModelInfo configuredInfo = new(
            configuredModel,
            display,
            providerDisplayName ?? configuredProvider,
            [AgentReasoningEffort.Low, AgentReasoningEffort.Medium, AgentReasoningEffort.High, AgentReasoningEffort.ExtraHigh],
            ParseReasoningEffort(configuredEffort));

        // 若用户配置了自定义 provider 且未提供 model_catalog_json，优先只突出自定义模型，同时保留其余选项便于按需切换。
        merged.Insert(0, configuredInfo);
        return merged;
    }

    private static string UnquoteTomlString(string raw)
    {
        string trimmed = raw.Trim();
        int commentIdx = -1;
        bool inQuotes = false;
        for (int i = 0; i < trimmed.Length; i++)
        {
            if (trimmed[i] == '"' && (i == 0 || trimmed[i - 1] != '\\'))
            {
                inQuotes = !inQuotes;
            }
            else if (trimmed[i] == '#' && !inQuotes)
            {
                commentIdx = i;
                break;
            }
        }

        if (commentIdx >= 0)
        {
            trimmed = trimmed[..commentIdx].Trim();
        }

        if (trimmed.Length >= 2 && ((trimmed[0] == '"' && trimmed[^1] == '"') || (trimmed[0] == '\'' && trimmed[^1] == '\'')))
        {
            return trimmed[1..^1].Trim();
        }

        return trimmed;
    }

    /// <summary>
    /// 解析 <c>codex app-server</c> 返回的 <c>model/list</c> 结果对象。
    /// </summary>
    /// <param name="result">JSON-RPC 响应中的 <c>result</c> 节点。</param>
    /// <returns>解析后的运行时自有模型列表。</returns>
    public static IReadOnlyList<AgentRuntimeModelInfo> ParseModelListResult(JsonElement result)
    {
        JsonElement listElement = default;
        if (result.ValueKind == JsonValueKind.Array)
        {
            listElement = result;
        }
        else if (result.ValueKind == JsonValueKind.Object)
        {
            if (result.TryGetProperty("data", out JsonElement dataProp) && dataProp.ValueKind == JsonValueKind.Array)
            {
                listElement = dataProp;
            }
            else if (result.TryGetProperty("models", out JsonElement modelsProp) && modelsProp.ValueKind == JsonValueKind.Array)
            {
                listElement = modelsProp;
            }
        }

        if (listElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<AgentRuntimeModelInfo> models = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement item in listElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string? id = item.TryGetProperty("id", out JsonElement idProp) && idProp.ValueKind == JsonValueKind.String
                ? idProp.GetString()?.Trim()
                : item.TryGetProperty("model", out JsonElement modelProp) && modelProp.ValueKind == JsonValueKind.String
                    ? modelProp.GetString()?.Trim()
                    : null;
            if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
            {
                continue;
            }

            string displayName = item.TryGetProperty("displayName", out JsonElement nameProp) && nameProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(nameProp.GetString())
                ? nameProp.GetString()!.Trim()
                : id;
            string? description = item.TryGetProperty("description", out JsonElement descProp) && descProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(descProp.GetString())
                ? descProp.GetString()!.Trim()
                : null;
            IReadOnlyList<AgentReasoningEffort>? efforts = ParseSupportedEfforts(item);
            AgentReasoningEffort? defaultEffort = item.TryGetProperty("defaultReasoningEffort", out JsonElement defProp) && defProp.ValueKind == JsonValueKind.String
                ? ParseReasoningEffort(defProp.GetString())
                : null;
            bool isDefault = item.TryGetProperty("isDefault", out JsonElement isDefaultProp)
                && isDefaultProp.ValueKind == JsonValueKind.True;
            AgentRuntimeModelInfo parsedModel = new(id, displayName, description, efforts, defaultEffort);
            if (isDefault)
            {
                models.Insert(0, parsedModel);
            }
            else
            {
                models.Add(parsedModel);
            }
        }

        return models;
    }

    /// <summary>
    /// 构造启动 <c>codex app-server</c> 时的命令行参数（含可选的 Peony 模型覆盖项）。
    /// </summary>
    /// <param name="request">任务执行请求。</param>
    /// <returns>命令行参数列表。</returns>
    public static IReadOnlyList<string> BuildAppServerArguments(AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<string> args = ["app-server"];
        if (request.EnvironmentVariables is not null
            && request.EnvironmentVariables.TryGetValue(BaseUrlEnvVar, out string? baseUrl)
            && !string.IsNullOrWhiteSpace(baseUrl))
        {
            string wireApi = request.EnvironmentVariables.TryGetValue(WireApiEnvVar, out string? configuredWire)
                && !string.IsNullOrWhiteSpace(configuredWire)
                ? configuredWire.Trim()
                : "responses";
            string? model = !string.IsNullOrWhiteSpace(request.ModelId)
                ? request.ModelId.Trim()
                : request.EnvironmentVariables.TryGetValue(ModelEnvVar, out string? envModel)
                    ? envModel?.Trim()
                    : null;

            args.Add("-c");
            args.Add("model_provider=\"peony\"");
            args.Add("-c");
            args.Add("model_providers.peony.name=\"Peony\"");
            args.Add("-c");
            args.Add($"model_providers.peony.base_url={JsonSerializer.Serialize(baseUrl.Trim())}");
            args.Add("-c");
            args.Add($"model_providers.peony.wire_api={JsonSerializer.Serialize(wireApi)}");
            args.Add("-c");
            args.Add("model_providers.peony.supports_websockets=false");
            if (request.EnvironmentVariables.ContainsKey(ApiKeyEnvVar))
            {
                args.Add("-c");
                args.Add($"model_providers.peony.env_key=\"{ApiKeyEnvVar}\"");
            }

            if (!string.IsNullOrWhiteSpace(model))
            {
                args.Add("-c");
                args.Add($"model={JsonSerializer.Serialize(model)}");
            }
        }

        return args;
    }

    /// <inheritdoc />
    public Task<AgentAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        return processRunner.ProbeAsync(
            "codex",
            "--version",
            "Install OpenAI Codex CLI (`codex`) to enable this runtime.",
            cancellationToken);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<AgentRunEvent> RunAsync(
        AgentRunRequest request,
        CancellationToken cancellationToken = default)
    {
        return AgentStreamRunner.RunWithAvailabilityCheckAsync(
            this,
            request,
            "Codex CLI is not installed.",
            (writer, token) => this.RunAppServerAsync(request, writer, token),
            cancellationToken);
    }

    private async Task RunAppServerAsync(
        AgentRunRequest request,
        System.Threading.Channels.ChannelWriter<AgentRunEvent> writer,
        CancellationToken cancellationToken)
    {
        bool sessionApproved = request.ExecutionMode == AgentExecutionMode.AutoHandle;
        bool terminalEmitted = false;
        RunUsageAccumulator usageAccumulator = new();
        TaskCompletionSource<bool> turnFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IStdioJsonRpcClient? rpcClient = null;

        try
        {
            IInteractiveProcessSession session = processRunner.StartInteractive(
                "codex",
                BuildAppServerArguments(request),
                request.FolderPath,
                request.EnvironmentVariables,
                cancellationToken);

            rpcClient = jsonRpcClientFactory.Create(
                session,
                onNotification: message =>
                {
                    CodexAppServerFrame frame = ParseAppServerMessage(message.RawLine);
                    if (frame.TokenUsage is { } snapshot)
                    {
                        usageAccumulator.SetTurnTotal(
                            request.ModelId,
                            snapshot.InputTokens,
                            snapshot.OutputTokens,
                            snapshot.CachedInputTokens,
                            snapshot.TotalTokens);
                    }

                    foreach (AgentRunEvent evt in frame.Events)
                    {
                        AgentRunEvent outgoing = evt;
                        if (evt is RunCompletedEvent completed)
                        {
                            terminalEmitted = true;
                            turnFinished.TrySetResult(true);
                            outgoing = completed.TotalTokenCount is not null
                                ? completed
                                : usageAccumulator.BuildCompletedEvent(completed.Summary ?? "Completed", request.ModelId);
                        }
                        else if (evt is RunFailedEvent)
                        {
                            terminalEmitted = true;
                            turnFinished.TrySetResult(true);
                        }

                        writer.TryWrite(outgoing);
                    }
                },
                onServerRequest: async message =>
                {
                    CodexAppServerFrame frame = ParseAppServerMessage(message.RawLine);
                    if (frame.PendingApproval is null || message.RawId is null)
                    {
                        return;
                    }

                    string decisionString = "decline";
                    if (sessionApproved)
                    {
                        decisionString = "accept";
                    }
                    else
                    {
                        ApprovalRequest approvalRequest = new(
                            Guid.CreateVersion7(),
                            request.TaskId,
                            frame.PendingApproval.Title,
                            "Codex approval request",
                            frame.PendingApproval.Preview);
                        ApprovalDecision decision = await approvalPolicy.EvaluateAsync(
                            request.ExecutionMode,
                            approvalRequest,
                            req => writer.TryWrite(new ApprovalRequiredEvent(
                                req.ApprovalId,
                                req.Title,
                                "Codex 请求执行受控操作，请确认是否放行。",
                                req.Preview)),
                            cancellationToken).ConfigureAwait(false);

                        if (decision.Action == ApprovalAction.AllowSession)
                        {
                            sessionApproved = true;
                            decisionString = "acceptForSession";
                        }
                        else if (decision.Action == ApprovalAction.AllowOnce)
                        {
                            decisionString = "accept";
                        }
                    }

                    if (rpcClient is not null)
                    {
                        await rpcClient.SendResponseAsync(
                            message.RawId.Value,
                            new { decision = decisionString },
                            cancellationToken).ConfigureAwait(false);
                    }
                });

            await using (rpcClient.ConfigureAwait(false))
            {
                rpcClient.StartReading(cancellationToken);
                writer.TryWrite(new StepUpdatedEvent("codex-app-server", "已启动本机 Codex app-server", $"Working directory: {request.FolderPath}", true));

                _ = await rpcClient.SendRequestAsync(
                    "initialize",
                    new { clientInfo = new { name = "Peony", version = "0.1.0" } },
                    cancellationToken).ConfigureAwait(false);

                string? selectedModel = !string.IsNullOrWhiteSpace(request.ModelId) ? request.ModelId.Trim() : null;
                string? threadId = request.ExternalSessionId;
                object threadStartParams = selectedModel is null
                    ? new
                    {
                        cwd = request.FolderPath,
                        approvalPolicy = request.ExecutionMode == AgentExecutionMode.AutoHandle ? "never" : "on-request",
                        sandbox = request.ExecutionMode == AgentExecutionMode.PlanOnly ? "read-only" : "workspace-write",
                    }
                    : new
                    {
                        cwd = request.FolderPath,
                        model = selectedModel,
                        approvalPolicy = request.ExecutionMode == AgentExecutionMode.AutoHandle ? "never" : "on-request",
                        sandbox = request.ExecutionMode == AgentExecutionMode.PlanOnly ? "read-only" : "workspace-write",
                    };
                JsonRpcMessage threadResponse = string.IsNullOrWhiteSpace(threadId)
                    ? await rpcClient.SendRequestAsync(
                        "thread/start",
                        threadStartParams,
                        cancellationToken).ConfigureAwait(false)
                    : await rpcClient.SendRequestAsync(
                        "thread/resume",
                        new { threadId },
                        cancellationToken).ConfigureAwait(false);

                CodexAppServerFrame threadFrame = ParseAppServerMessage(threadResponse.RawLine);
                if (!string.IsNullOrWhiteSpace(threadFrame.ThreadId))
                {
                    threadId = threadFrame.ThreadId;
                }

                if (!string.IsNullOrWhiteSpace(threadFrame.ModelId))
                {
                    usageAccumulator.RecordModel(threadFrame.ModelId);
                    selectedModel ??= threadFrame.ModelId;
                }

                foreach (AgentRunEvent evt in threadFrame.Events)
                {
                    writer.TryWrite(evt);
                }

                if (string.IsNullOrWhiteSpace(threadId))
                {
                    writer.TryWrite(new RunFailedEvent("codex_thread_error", "Codex app-server did not return a valid thread id."));
                    terminalEmitted = true;
                    return;
                }

                string? codexEffort = MapReasoningEffort(request.ReasoningEffort);
                Dictionary<string, object> turnStartParams = new(StringComparer.Ordinal)
                {
                    ["threadId"] = threadId,
                    ["input"] = new object[] { new { type = "text", text = request.Prompt } },
                };
                if (selectedModel is not null)
                {
                    turnStartParams["model"] = selectedModel;
                }

                if (codexEffort is not null)
                {
                    turnStartParams["effort"] = codexEffort;
                }

                JsonRpcMessage turnStartResponse = await rpcClient.SendRequestAsync(
                    "turn/start",
                    turnStartParams,
                    cancellationToken).ConfigureAwait(false);

                if (turnStartResponse.Error is { ValueKind: JsonValueKind.Object } errorObj)
                {
                    string errMsg = errorObj.TryGetProperty("message", out JsonElement m) ? m.GetString() ?? "Codex turn/start failed." : "Codex turn/start failed.";
                    writer.TryWrite(new RunFailedEvent("codex_turn_error", errMsg));
                    terminalEmitted = true;
                    return;
                }

                using CancellationTokenRegistration cancelReg = cancellationToken.Register(() => turnFinished.TrySetCanceled(cancellationToken));
                _ = await Task.WhenAny(turnFinished.Task, rpcClient.WaitForReaderCompletionAsync()).ConfigureAwait(false);

                if (!terminalEmitted)
                {
                    string stderr = session.GetStandardErrorSnapshot();
                    if (!string.IsNullOrWhiteSpace(stderr))
                    {
                        writer.TryWrite(new RunFailedEvent("codex_app_server_error", stderr));
                    }
                    else
                    {
                        writer.TryWrite(usageAccumulator.BuildCompletedEvent("Completed", selectedModel));
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelled by user.
        }
        catch (Exception ex)
        {
            if (!terminalEmitted)
            {
                writer.TryWrite(new RunFailedEvent("codex_app_server_error", ex.Message));
            }
        }
        finally
        {
            writer.TryComplete();
        }
    }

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
