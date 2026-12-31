// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Agents.GithubCopilot;

/// <summary>
/// GitHub Copilot 本机智能体运行时适配器，基于官方 <c>Microsoft.Copilot.SDK</c> 实现流式输出、会话续跑与权限审批桥接。
/// </summary>
/// <param name="approvalPolicy">统一审批决策策略。</param>
public sealed class GithubCopilotAgentAdapter(IApprovalPolicy approvalPolicy) : IAgentAdapter, IRuntimeModelCatalogProvider
{
    private const string BaseUrlEnvVar = "PEONYAI_COPILOT_BASE_URL";
    private const string ApiKeyEnvVar = "PEONYAI_COPILOT_API_KEY";

    private static readonly AgentDescriptor descriptorInstance = new(
        "github-copilot",
        "GitHub Copilot",
        "GitHub Copilot 官方 .NET SDK 运行时",
        AgentOrigin.External,
        "#0f8a5f",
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
        timeout.CancelAfter(TimeSpan.FromSeconds(25));

        await using CopilotClient client = CreateClient();
        await client.StartAsync(timeout.Token).ConfigureAwait(false);
        var models = await client.ListModelsAsync(timeout.Token).ConfigureAwait(false);
        List<AgentRuntimeModelInfo> result = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (var model in models)
        {
            if (string.IsNullOrWhiteSpace(model.Id) || !seen.Add(model.Id))
            {
                continue;
            }

            IReadOnlyList<AgentReasoningEffort>? efforts;
            if (model.Capabilities?.Supports?.ReasoningEffort == false)
            {
                efforts = [];
            }
            else if (model.SupportedReasoningEfforts is not null)
            {
                List<AgentReasoningEffort> parsedList = [];
                foreach (string raw in model.SupportedReasoningEfforts)
                {
                    if (ParseReasoningEffort(raw) is AgentReasoningEffort parsed && !parsedList.Contains(parsed))
                    {
                        parsedList.Add(parsed);
                    }
                }

                efforts = parsedList;
            }
            else
            {
                efforts = null;
            }

            result.Add(new AgentRuntimeModelInfo(
                model.Id,
                string.IsNullOrWhiteSpace(model.Name) ? model.Id : model.Name,
                model.Vendor,
                efforts,
                ParseReasoningEffort(model.DefaultReasoningEffort)));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<AgentAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            await using CopilotClient client = CreateClient();
            await client.StartAsync(timeout.Token).ConfigureAwait(false);
            await client.PingAsync(cancellationToken: timeout.Token).ConfigureAwait(false);
            return new AgentAvailability(true, (await client.GetStatusAsync(timeout.Token).ConfigureAwait(false)).Version);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new AgentAvailability(false, Message: $"Copilot SDK runtime is unavailable: {ex.Message}");
        }
    }

    /// <inheritdoc />
    public IAsyncEnumerable<AgentRunEvent> RunAsync(
        AgentRunRequest request,
        CancellationToken cancellationToken = default)
    {
        return AgentStreamRunner.RunWithAvailabilityCheckAsync(
            this,
            request,
            "Copilot SDK runtime is unavailable.",
            (writer, token) => this.RunWithSdkAsync(request, writer, token),
            cancellationToken);
    }

    private async Task RunWithSdkAsync(
        AgentRunRequest request,
        ChannelWriter<AgentRunEvent> writer,
        CancellationToken cancellationToken)
    {
        bool sessionApproved = request.ExecutionMode == AgentExecutionMode.AutoHandle;
        bool terminalEmitted = false;

        async Task<PermissionDecision> HandlePermissionAsync(PermissionRequest permRequest, PermissionInvocation invocation)
        {
            if (request.ExecutionMode == AgentExecutionMode.PlanOnly)
            {
                return new PermissionDecisionReject { Feedback = "Task is running in PlanOnly (read-only) mode." };
            }

            if (sessionApproved)
            {
                return new PermissionDecisionApproved();
            }

            string title = $"GitHub Copilot 请求权限：{permRequest.GetType().Name}";
            string preview = $"session={invocation.SessionId}";
            ApprovalRequest approvalRequest = new(Guid.CreateVersion7(), request.TaskId, title, "GitHub Copilot permission request", preview);
            ApprovalDecision decision = await approvalPolicy.EvaluateAsync(
                request.ExecutionMode,
                approvalRequest,
                req => writer.TryWrite(new ApprovalRequiredEvent(req.ApprovalId, req.Title, "GitHub Copilot 请求执行受控操作，请确认是否放行。", req.Preview)),
                cancellationToken).ConfigureAwait(false);

            if (decision.Action == ApprovalAction.Deny)
            {
                return new PermissionDecisionReject { Feedback = decision.Comment ?? "Denied by user." };
            }

            if (decision.Action == ApprovalAction.AllowSession)
            {
                sessionApproved = true;
                return new PermissionDecisionApproved();
            }

            return new PermissionDecisionApproveOnce();
        }

        try
        {
            await using CopilotClient client = CreateClient(request.FolderPath);
            await client.StartAsync(cancellationToken).ConfigureAwait(false);

            SessionInferenceOptions inferenceOptions = CreateInferenceOptions(request, out bool useCustomProvider);
            SessionGitHubOptions githubOptions = useCustomProvider
                ? new SessionGitHubOptions { Capi = new Microsoft.Copilot.CapiSessionOptions { Enabled = false } }
                : new SessionGitHubOptions();
            string? selectedModel = !string.IsNullOrWhiteSpace(request.ModelId) ? request.ModelId.Trim() : null;
            await using CopilotSession session = string.IsNullOrWhiteSpace(request.ExternalSessionId)
                ? await client.CreateSessionAsync(
                    new CreateSessionOptions
                    {
                        Model = selectedModel,
                        WorkingDirectory = request.FolderPath,
                        Events = new() { Streaming = true },
                        Permissions = new() { OnRequest = HandlePermissionAsync },
                        Inference = inferenceOptions,
                        GitHub = githubOptions,
                    },
                    cancellationToken).ConfigureAwait(false)
                : await client.ResumeSessionAsync(
                    request.ExternalSessionId,
                    new ResumeSessionOptions
                    {
                        Model = selectedModel,
                        WorkingDirectory = request.FolderPath,
                        Events = new() { Streaming = true },
                        Permissions = new() { OnRequest = HandlePermissionAsync },
                        Inference = inferenceOptions,
                        GitHub = githubOptions,
                    },
                    cancellationToken).ConfigureAwait(false);

            writer.TryWrite(new SessionBoundEvent(session.SessionId));
            writer.TryWrite(new StepUpdatedEvent("copilot-sdk", "已通过官方 SDK 连接 GitHub Copilot", $"Session: {session.SessionId}", true));

            TaskCompletionSource idleSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
            RunUsageAccumulator usageAccumulator = new();
            using IDisposable subDelta = session.On<AssistantMessageDeltaEvent>(evt =>
            {
                if (!string.IsNullOrEmpty(evt.Data?.DeltaContent))
                {
                    writer.TryWrite(new TextDeltaEvent(evt.Data.DeltaContent));
                }
            });
            using IDisposable subUsage = session.On<AssistantUsageEvent>(evt =>
            {
                if (evt.Data is null)
                {
                    return;
                }

                usageAccumulator.AddCall(
                    modelId: evt.Data.Model,
                    inputTokens: ToTokenCount(evt.Data.InputTokens),
                    outputTokens: ToTokenCount(evt.Data.OutputTokens),
                    cachedInputTokens: ToTokenCount(evt.Data.CacheReadTokens));
            });
            using IDisposable subTool = session.On<ToolExecutionStartEvent>(evt =>
            {
                string toolName = evt.Data?.ToolName ?? "tool";
                string? callId = evt.Data?.ToolCallId;
                writer.TryWrite(new StepUpdatedEvent($"copilot-tool-{callId ?? Guid.CreateVersion7().ToString("N")}", $"Copilot 调用工具：{toolName}", null, false)
                {
                    ToolStatus = "in_progress",
                });
            });
            using IDisposable subToolComplete = session.On<ToolExecutionCompleteEvent>(evt =>
            {
                if (evt.Data is { ToolCallId: { Length: > 0 } callId, Success: bool success })
                {
                    writer.TryWrite(new StepUpdatedEvent($"copilot-tool-{callId}", string.Empty, null, true)
                    {
                        ToolStatus = success ? "completed" : "failed",
                    });
                }
            });
            using IDisposable subError = session.On<SessionErrorEvent>(evt =>
            {
                terminalEmitted = true;
                writer.TryWrite(new RunFailedEvent("copilot_sdk_error", evt.Data?.Message ?? "Copilot session error."));
                idleSignal.TrySetResult();
            });
            using IDisposable subIdle = session.On<SessionIdleEvent>(_ => idleSignal.TrySetResult());

            await using CancellationTokenRegistration cancelReg = cancellationToken.Register(() => idleSignal.TrySetCanceled(cancellationToken));

            await session.SendAsync(request.Prompt, cancellationToken).ConfigureAwait(false);
            await idleSignal.Task.ConfigureAwait(false);

            if (!terminalEmitted)
            {
                writer.TryWrite(usageAccumulator.BuildCompletedEvent("Completed", selectedModel));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            writer.TryWrite(new RunFailedEvent("cancelled", "GitHub Copilot execution was cancelled."));
        }
        catch (OperationCanceledException)
        {
            writer.TryWrite(new RunFailedEvent("dependency_interrupted", "A GitHub Copilot dependency interrupted the operation."));
        }
        catch (Exception ex)
        {
            writer.TryWrite(new RunFailedEvent("copilot_sdk_error", ex.Message));
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private static SessionInferenceOptions CreateInferenceOptions(AgentRunRequest request, out bool useCustomProvider)
    {
        useCustomProvider = false;
        string? mapped = request.ReasoningEffort switch
        {
            AgentReasoningEffort.Low => "low",
            AgentReasoningEffort.Medium => "medium",
            AgentReasoningEffort.High => "high",
            AgentReasoningEffort.ExtraHigh => "xhigh",
            _ => null,
        };
        SessionInferenceOptions options = mapped is null
            ? new SessionInferenceOptions()
            : new SessionInferenceOptions { ReasoningEffort = mapped };

        if (request.EnvironmentVariables is not null
            && request.EnvironmentVariables.TryGetValue(BaseUrlEnvVar, out string? baseUrl)
            && !string.IsNullOrWhiteSpace(baseUrl))
        {
            request.EnvironmentVariables.TryGetValue(ApiKeyEnvVar, out string? apiKey);
            options.Providers =
            [
                new Microsoft.Copilot.NamedProviderConfig
                {
                    Name = "peony",
                    Type = "anthropic",
                    BaseUrl = baseUrl.Trim(),
                    ApiKey = apiKey,
                },
            ];
            options.DefaultProvider = "peony";
            useCustomProvider = true;
        }

        return options;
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

    private static CopilotClient CreateClient(string? workingDirectory = null)
    {
        return new CopilotClient(new CopilotClientOptions
        {
            Mode = CopilotClientMode.CodingAgent,
            Runtime = RuntimeConnection.ForSpawnedStdio(workingDirectory: workingDirectory),
        });
    }

    private static long? ToTokenCount(double? value) =>
        value is >= 0 and <= long.MaxValue && double.IsFinite(value.Value)
            ? (long)Math.Round(value.Value)
            : null;
}
