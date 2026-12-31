// Copyright (c) ShuaiHua Du. All rights reserved.

using System.Text.Json;

namespace PeonyAI.Agents.PiAgent;

/// <summary>
/// Pi Agent 本机智能体运行时适配器。
/// </summary>
/// <param name="processRunner">外部进程运行器。</param>
public sealed class PiAgentAdapter(IExternalProcessRunner processRunner) : IAgentAdapter, IRuntimeModelCatalogProvider
{
    private const string PeonyProviderId = "peony";
    private const string BaseUrlEnvVar = "PEONYAI_PI_BASE_URL";
    private const string ApiKeyEnvVar = "PEONYAI_PI_API_KEY";
    private const string ModelEnvVar = "PEONYAI_PI_MODEL";

    private static readonly AgentDescriptor descriptorInstance = new(
        "pi-agent",
        "Pi Agent",
        "Pi Agent 本机运行时",
        AgentOrigin.External,
        "#7c3aed",
        new AgentCapabilities(true, true, true, false));

    /// <inheritdoc />
    public AgentDescriptor Descriptor => descriptorInstance;

    /// <inheritdoc />
    public AgentModelSelectionPolicy ModelSelectionPolicy => AgentModelSelectionPolicy.PeonyOnly;

    /// <inheritdoc />
    public IReadOnlyList<AgentReasoningEffort> DefaultReasoningEfforts =>
        [AgentReasoningEffort.None, AgentReasoningEffort.Low, AgentReasoningEffort.Medium, AgentReasoningEffort.High, AgentReasoningEffort.ExtraHigh];

    /// <inheritdoc />
    public Task<IReadOnlyList<AgentRuntimeModelInfo>> ListRuntimeModelsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgentRuntimeModelInfo>>([]);

    /// <inheritdoc />
    public Task<AgentAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        return processRunner.ProbeAsync(
            "pi",
            "--version",
            "Install Pi Agent CLI (`pi`) to enable this runtime.",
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
            yield return new RunFailedEvent("runtime_unavailable", availability.Message ?? "Pi Agent CLI is not installed.");
            yield break;
        }

        string? tempAgentDir = null;
        IReadOnlyDictionary<string, string>? environment = request.EnvironmentVariables;
        bool usePeonyBridge = TryGetBridgeConfig(request, out string? bridgeBaseUrl, out string? bridgeModel);
        if (usePeonyBridge)
        {
            tempAgentDir = CreateTemporaryAgentDirectory(bridgeBaseUrl!, bridgeModel!);
            Dictionary<string, string> merged = environment is not null
                ? new Dictionary<string, string>(environment, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
            merged["PI_CODING_AGENT_DIR"] = tempAgentDir;
            environment = merged;
        }

        IReadOnlyList<string> args = BuildArguments(request);
        yield return new StepUpdatedEvent("pi-start", "已启动本机 Pi Agent", $"Working directory: {request.FolderPath}", true);

        StringBuilder stderr = new();
        bool receivedText = false;

        try
        {
            await foreach (string line in processRunner.StreamLinesAsync(
                "pi",
                args,
                request.FolderPath,
                stderr,
                environment,
                cancellationToken).ConfigureAwait(false))
            {
                receivedText = true;
                yield return new TextDeltaEvent(line + "\n");
            }
        }
        finally
        {
            if (tempAgentDir is not null)
            {
                try
                {
                    Directory.Delete(tempAgentDir, recursive: true);
                }
                catch (IOException)
                {
                    // 忽略临时目录清理失败。
                }
                catch (UnauthorizedAccessException)
                {
                    // 忽略临时目录清理失败。
                }
            }
        }

        if (!receivedText && stderr.Length > 0)
        {
            yield return new RunFailedEvent("pi_cli_error", stderr.ToString().Trim());
            yield break;
        }

        yield return new RunCompletedEvent("Completed");
    }

    /// <summary>
    /// 构造调用本机 <c>pi</c> CLI 的命令行参数列表。
    /// </summary>
    /// <param name="request">任务执行请求。</param>
    /// <returns>命令行参数列表。</returns>
    public static IReadOnlyList<string> BuildArguments(AgentRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<string> args = [];
        if (TryGetBridgeConfig(request, out _, out string? bridgeModel))
        {
            args.Add("--provider");
            args.Add(PeonyProviderId);
            args.Add("--model");
            args.Add(bridgeModel!);
            args.Add("--no-session");
        }
        else if (!string.IsNullOrWhiteSpace(request.ModelId))
        {
            args.Add("--model");
            args.Add(request.ModelId.Trim());
        }

        string? thinking = request.ReasoningEffort switch
        {
            AgentReasoningEffort.None => "off",
            AgentReasoningEffort.Low => "low",
            AgentReasoningEffort.Medium => "medium",
            AgentReasoningEffort.High => "high",
            AgentReasoningEffort.ExtraHigh => "xhigh",
            _ => null,
        };
        if (thinking is not null)
        {
            args.Add("--thinking");
            args.Add(thinking);
        }

        args.Add("-p");
        args.Add(request.Prompt);
        return args;
    }

    private static bool TryGetBridgeConfig(AgentRunRequest request, out string? baseUrl, out string? model)
    {
        baseUrl = null;
        model = null;
        if (request.EnvironmentVariables is null
            || !request.EnvironmentVariables.TryGetValue(BaseUrlEnvVar, out string? rawUrl)
            || string.IsNullOrWhiteSpace(rawUrl))
        {
            return false;
        }

        string? resolvedModel = !string.IsNullOrWhiteSpace(request.ModelId)
            ? request.ModelId.Trim()
            : request.EnvironmentVariables.TryGetValue(ModelEnvVar, out string? envModel)
                ? envModel?.Trim()
                : null;
        if (string.IsNullOrWhiteSpace(resolvedModel))
        {
            return false;
        }

        baseUrl = rawUrl.Trim();
        model = resolvedModel;
        return true;
    }

    private static string CreateTemporaryAgentDirectory(string baseUrl, string model)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"peony-pi-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(dir);
        object modelsConfig = new
        {
            providers = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [PeonyProviderId] = new
                {
                    baseUrl,
                    api = "anthropic-messages",
                    // 仅写入环境变量名，Pi Agent 会从子进程环境读取实际令牌，避免密钥落盘。
                    apiKey = ApiKeyEnvVar,
                    compat = new
                    {
                        supportsEagerToolInputStreaming = false,
                    },
                    models = new object[]
                    {
                        new
                        {
                            id = model,
                            reasoning = true,
                        },
                    },
                },
            },
        };
        File.WriteAllText(Path.Combine(dir, "models.json"), JsonSerializer.Serialize(modelsConfig));
        return dir;
    }
}
