// Copyright (c) ShuaiHua Du. All rights reserved.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PeonyAI.AgentClientProtocol;
using PeonyAI.Agents.ClaudeCode;
using PeonyAI.Agents.Codex;
using PeonyAI.Agents.GithubCopilot;
using PeonyAI.Agents.PiAgent;
using PeonyAI.Models;

namespace PeonyAI.Tests;

[TestClass]
public sealed class AgentRegistryAndApprovalTests
{
    [TestMethod]
    public void SharedContracts_AreDefinedInAbstractions()
    {
        // Arrange
        Type[] contracts =
        [
            typeof(TaskRecord), typeof(TaskEventRecord),
            typeof(AgentRegisterStatus), typeof(AgentCatalog),
            typeof(IntegratedAgentUpdateCheckResult), typeof(IntegratedAgentInstallResult),
            typeof(RuntimeEnvironmentStatus), typeof(RuntimeInstallResult),
            typeof(ModelConnectionTestResult), typeof(OperationResult<>),
        ];

        // Act
        string?[] declaringAssemblies = contracts.Select(contract => contract.Assembly.GetName().Name).ToArray();

        // Assert
        foreach (string? assemblyName in declaringAssemblies)
        {
            Assert.AreEqual("PeonyAI.Abstractions", assemblyName);
        }
    }

    [TestMethod]
    public void AcpAgentAdapter_ParsesSessionUpdatesAndPermissionRequests()
    {
        // Arrange
        const string ChunkLine = """{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"s1","update":{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":"Hello ACP!"}}}}""";
        const string ToolLine = """{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"s1","update":{"sessionUpdate":"tool_call","toolCallId":"tc-1","title":"Read README.md","status":"completed"}}}""";
        const string PermissionLine = """{"jsonrpc":"2.0","id":7,"method":"session/request_permission","params":{"sessionId":"s1","toolCall":{"toolCallId":"tc-2","title":"Edit config.json","rawInput":{"path":"config.json"}},"options":[{"optionId":"opt-allow","name":"Allow once","kind":"allow_once"},{"optionId":"opt-always","name":"Allow always","kind":"allow_always"},{"optionId":"opt-reject","name":"Reject","kind":"reject_once"}]}}""";

        // Act
        AcpProtocolFrame chunkFrame = AcpAgentAdapter.ParseFrame(ChunkLine);
        AcpProtocolFrame toolFrame = AcpAgentAdapter.ParseFrame(ToolLine);
        AcpProtocolFrame permissionFrame = AcpAgentAdapter.ParseFrame(PermissionLine);

        // Assert
        TextDeltaEvent delta = Assert.IsInstanceOfType<TextDeltaEvent>(chunkFrame.Events[0]);
        Assert.AreEqual("Hello ACP!", delta.Delta);

        StepUpdatedEvent step = Assert.IsInstanceOfType<StepUpdatedEvent>(toolFrame.Events[0]);
        Assert.AreEqual("Read README.md", step.Summary);
        Assert.IsTrue(step.Completed);
        Assert.AreEqual("completed", step.ToolStatus);

        Assert.IsNotNull(permissionFrame.PermissionPrompt);
        Assert.AreEqual("Edit config.json", permissionFrame.PermissionPrompt.ActionTitle);
        Assert.AreEqual("opt-allow", AcpAgentAdapter.SelectPermissionOption(permissionFrame.PermissionPrompt.Options, ApprovalAction.AllowOnce));
        Assert.AreEqual("opt-always", AcpAgentAdapter.SelectPermissionOption(permissionFrame.PermissionPrompt.Options, ApprovalAction.AllowSession));
        Assert.AreEqual("opt-reject", AcpAgentAdapter.SelectPermissionOption(permissionFrame.PermissionPrompt.Options, ApprovalAction.Deny));
        Assert.AreEqual("opt-allow", AcpAgentAdapter.SelectPermissionOption(permissionFrame.PermissionPrompt.Options, ApprovalAction.AllowSession, singleUse: true));
        Assert.IsNull(AcpAgentAdapter.SelectPermissionOption(
            permissionFrame.PermissionPrompt.Options.Where(static option => option.Behavior == "allow_always").ToArray(),
            ApprovalAction.AllowOnce, singleUse: true));
    }

    [TestMethod]
    public void AcpAgentAdapter_ReplacesPlanWithStructuredSnapshotIncludingEmptyPlan()
    {
        // Arrange
        const string Plan = """{"jsonrpc":"2.0","method":"session/update","params":{"update":{"sessionUpdate":"plan","entries":[{"content":"Read workspace","status":"completed"},{"content":"Check results","status":"unknown"}]}}}""";
        const string EmptyPlan = """{"jsonrpc":"2.0","method":"session/update","params":{"update":{"sessionUpdate":"plan","entries":[]}}}""";

        // Act
        RunTodoUpdatedEvent plan = Assert.IsInstanceOfType<RunTodoUpdatedEvent>(AcpAgentAdapter.ParseFrame(Plan).Events.Single());
        RunTodoUpdatedEvent empty = Assert.IsInstanceOfType<RunTodoUpdatedEvent>(AcpAgentAdapter.ParseFrame(EmptyPlan).Events.Single());

        // Assert
        CollectionAssert.AreEqual(new RunTodoItem[] { new("Read workspace", "completed"), new("Check results", "pending") }, plan.Items.ToArray());
        Assert.IsEmpty(empty.Items);
    }

    [TestMethod]
    public async Task AgentRuntimeInstaller_MapsSupportedNpmPackagesAndHandlesBuiltInAsync()
    {
        // Arrange
        AgentRuntimeInstaller installer = new();

        // Act
        bool hasCodex = AgentRuntimeInstaller.TryGetNpmPackage("codex", out string codexPkg);
        bool hasClaude = AgentRuntimeInstaller.TryGetNpmPackage("claude-code", out string claudePkg);
        bool hasCopilot = AgentRuntimeInstaller.TryGetNpmPackage("github-copilot", out string copilotPkg);
        bool hasPi = AgentRuntimeInstaller.TryGetNpmPackage("pi-agent", out string piPkg);
        IntegratedAgentInstallResult peonyResult = await installer.InstallLatestAsync("peony").ConfigureAwait(false);
        IntegratedAgentInstallResult acpResult = await installer.InstallLatestAsync("acp").ConfigureAwait(false);

        // Assert
        Assert.IsTrue(hasCodex);
        Assert.AreEqual("@openai/codex@latest", codexPkg);
        Assert.IsTrue(hasClaude);
        Assert.AreEqual("@anthropic-ai/claude-code@latest", claudePkg);
        Assert.IsFalse(hasCopilot);
        Assert.AreEqual(string.Empty, copilotPkg);
        Assert.IsTrue(hasPi);
        Assert.AreEqual("@mariozechner/pi-coding-agent@latest", piPkg);
        Assert.IsTrue(peonyResult.Success);
        Assert.IsFalse(acpResult.Success);
        Assert.AreEqual("2.1.337", AgentRuntimeInstaller.ExtractSemVer("2.1.337 (Claude Code)"));
        Assert.IsFalse(AgentRuntimeInstaller.IsNewerVersion("2.1.337 (Claude Code)", "2.1.337"));
        Assert.IsTrue(AgentRuntimeInstaller.IsNewerVersion("2.1.19 (Claude Code)", "2.1.337"));
        Assert.IsFalse(AgentRuntimeInstaller.IsNewerVersion("2.2.0", "2.1.337"));
    }

    [TestMethod]
    public async Task InMemoryApprovalBroker_ResumesPendingRequestOnDecisionAsync()
    {
        // Arrange
        InMemoryApprovalBroker broker = new();
        Guid approvalId = Guid.CreateVersion7();
        ApprovalRequest request = new(approvalId, Guid.CreateVersion7(), "确认执行", "运行整理脚本", "python clean.py");

        // Act
        Task<ApprovalDecision> waitTask = broker.RequestApprovalAsync(request);
        bool submitted = broker.SubmitDecision(approvalId, new ApprovalDecision(ApprovalAction.AllowSession, "ok"));
        ApprovalDecision decision = await waitTask.ConfigureAwait(false);

        // Assert
        Assert.IsTrue(submitted);
        Assert.AreEqual(ApprovalAction.AllowSession, decision.Action);
        Assert.IsFalse(broker.SubmitDecision(approvalId, new ApprovalDecision(ApprovalAction.Deny)));
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task GithubCopilot_CheckAvailability_UsesBundledRuntimeWithoutGlobalCliAsync()
    {
        // Arrange
        GithubCopilotAgentAdapter adapter = new(new DefaultApprovalPolicy(null));
        string? originalPath = Environment.GetEnvironmentVariable("PATH");
        string? originalRuntimePath = Environment.GetEnvironmentVariable("COPILOT_CLI_PATH");
        string? originalConnection = Environment.GetEnvironmentVariable("COPILOT_SDK_DEFAULT_CONNECTION");
        try
        {
            Environment.SetEnvironmentVariable("PATH", Path.Combine(Path.GetTempPath(), $"peonyai-no-cli-{Guid.NewGuid():N}"));
            Environment.SetEnvironmentVariable("COPILOT_CLI_PATH", null);
            Environment.SetEnvironmentVariable("COPILOT_SDK_DEFAULT_CONNECTION", "inprocess");

            // Act
            AgentAvailability availability = await adapter.CheckAvailabilityAsync().ConfigureAwait(false);

            // Assert
            Assert.IsTrue(availability.IsAvailable, availability.Message);
            Assert.IsFalse(string.IsNullOrWhiteSpace(availability.Version));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", originalPath);
            Environment.SetEnvironmentVariable("COPILOT_CLI_PATH", originalRuntimePath);
            Environment.SetEnvironmentVariable("COPILOT_SDK_DEFAULT_CONNECTION", originalConnection);
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task GithubCopilot_CheckAvailability_RejectsMissingSpawnedRuntimeAsync()
    {
        // Arrange
        GithubCopilotAgentAdapter adapter = new(new DefaultApprovalPolicy(null));
        string? originalRuntimePath = Environment.GetEnvironmentVariable("COPILOT_CLI_PATH");
        string? originalConnection = Environment.GetEnvironmentVariable("COPILOT_SDK_DEFAULT_CONNECTION");
        try
        {
            Environment.SetEnvironmentVariable("COPILOT_CLI_PATH", Path.Combine(Path.GetTempPath(), $"peonyai-missing-runtime-{Guid.NewGuid():N}"));
            Environment.SetEnvironmentVariable("COPILOT_SDK_DEFAULT_CONNECTION", "inprocess");

            // Act
            AgentAvailability availability = await adapter.CheckAvailabilityAsync().ConfigureAwait(false);

            // Assert
            Assert.IsFalse(availability.IsAvailable);
            Assert.IsNotNull(availability.Message);
            StringAssert.Contains(availability.Message, "Copilot SDK runtime is unavailable:");
        }
        finally
        {
            Environment.SetEnvironmentVariable("COPILOT_CLI_PATH", originalRuntimePath);
            Environment.SetEnvironmentVariable("COPILOT_SDK_DEFAULT_CONNECTION", originalConnection);
        }
    }

    [TestMethod]
    public async Task GithubCopilot_CheckAvailability_PropagatesCancellationAsync()
    {
        // Arrange
        GithubCopilotAgentAdapter adapter = new(new DefaultApprovalPolicy(null));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        // Act
        // Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => adapter.CheckAvailabilityAsync(cancellation.Token)).ConfigureAwait(false);
    }

    [TestMethod]
    public void ReasoningEffort_AdaptersAndBridge_MapExpectedLevels()
    {
        // Arrange
        AgentRunRequest claudeMax = new(Guid.CreateVersion7(), "/tmp", "hello", AgentExecutionMode.PlanOnly, ModelId: "gpt-6.1-sol")
        {
            ReasoningEffort = AgentReasoningEffort.ExtraHigh,
        };
        AgentRunRequest piOff = new(Guid.CreateVersion7(), "/tmp", "hello", AgentExecutionMode.AskBeforeEdit)
        {
            ReasoningEffort = AgentReasoningEffort.None,
        };
        using JsonDocument anthropicDoc = JsonDocument.Parse("""
        {
          "model": "gpt-6.1-sol",
          "messages": [{ "role": "user", "content": "hi" }],
          "output_config": { "effort": "max" }
        }
        """);

        // Act
        IReadOnlyList<string> claudeArgs = ClaudeCodeAgentAdapter.BuildArguments(claudeMax);
        IReadOnlyDictionary<string, string>? claudeEnv = ClaudeCodeAgentAdapter.BuildProcessEnvironment(claudeMax);
        IReadOnlyList<string> piArgs = PiAgentAdapter.BuildArguments(piOff);
        AnthropicMessagesBridge.TranslatedRequest translated = AnthropicMessagesBridge.TranslateRequest(anthropicDoc.RootElement, "gpt-6.1-sol");
        ReasoningOptions? meaiReasoning = PeonyAgentAdapter.CreateReasoningOptions(AgentReasoningEffort.High);

        // Assert
        Assert.IsNotNull(claudeEnv);
        Assert.AreEqual("max", claudeEnv["CLAUDE_CODE_EFFORT_LEVEL"]);
        CollectionAssert.DoesNotContain(claudeArgs.ToList(), "--effort");
        CollectionAssert.Contains(piArgs.ToList(), "--thinking");
        CollectionAssert.Contains(piArgs.ToList(), "off");
        Assert.AreEqual(ReasoningEffort.ExtraHigh, translated.Options.Reasoning?.Effort);
        Assert.AreEqual(ReasoningEffort.High, meaiReasoning?.Effort);
        Assert.IsNull(PeonyAgentAdapter.CreateReasoningOptions(null));
    }

    [TestMethod]
    public void ClaudeCodeAgentAdapter_BuildArguments_MapsExecutionModesToPermissionMode()
    {
        // Arrange
        AgentRunRequest autoHandle = new(Guid.CreateVersion7(), "/tmp", "write file", AgentExecutionMode.AutoHandle);
        AgentRunRequest planOnly = new(Guid.CreateVersion7(), "/tmp", "plan task", AgentExecutionMode.PlanOnly);
        AgentRunRequest askBeforeEdit = new(Guid.CreateVersion7(), "/tmp", "edit file", AgentExecutionMode.AskBeforeEdit);

        // Act
        List<string> autoArgs = ClaudeCodeAgentAdapter.BuildArguments(autoHandle).ToList();
        List<string> planArgs = ClaudeCodeAgentAdapter.BuildArguments(planOnly).ToList();
        List<string> askArgs = ClaudeCodeAgentAdapter.BuildArguments(askBeforeEdit).ToList();

        // Assert
        int autoModeIndex = autoArgs.IndexOf("--permission-mode");
        Assert.IsTrue(autoModeIndex >= 0 && autoModeIndex + 1 < autoArgs.Count);
        Assert.AreEqual("bypassPermissions", autoArgs[autoModeIndex + 1]);

        int planModeIndex = planArgs.IndexOf("--permission-mode");
        Assert.IsTrue(planModeIndex >= 0 && planModeIndex + 1 < planArgs.Count);
        Assert.AreEqual("plan", planArgs[planModeIndex + 1]);

        CollectionAssert.DoesNotContain(askArgs, "bypassPermissions");
    }

    [TestMethod]
    public void ExternalBridgeAdapters_IncludeRoutingOverridesWithoutLeakingApiKey()
    {
        // Arrange
        AgentRunRequest claudeRequest = new(
            Guid.CreateVersion7(),
            "/tmp",
            "hi",
            AgentExecutionMode.PlanOnly,
            ModelId: "gpt-6.1-sol",
            EnvironmentVariables: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ANTHROPIC_BASE_URL"] = "http://127.0.0.1:19900/compat/anthropic/p1",
                ["ANTHROPIC_API_KEY"] = "secret-token-value",
                ["ANTHROPIC_MODEL"] = "gpt-6.1-sol",
            });
        AgentRunRequest piRequest = new(
            Guid.CreateVersion7(),
            "/tmp",
            "hi",
            AgentExecutionMode.PlanOnly,
            EnvironmentVariables: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["PEONYAI_PI_BASE_URL"] = "http://127.0.0.1:19900/compat/anthropic/p1",
                ["PEONYAI_PI_API_KEY"] = "secret-token-value",
                ["PEONYAI_PI_MODEL"] = "gpt-6.1-sol",
            });

        // Act
        IReadOnlyList<string> claudeArgs = ClaudeCodeAgentAdapter.BuildArguments(claudeRequest);
        IReadOnlyList<string> piArgs = PiAgentAdapter.BuildArguments(piRequest);

        // Assert
        int settingsIdx = claudeArgs.ToList().IndexOf("--settings");
        Assert.IsTrue(settingsIdx >= 0 && settingsIdx + 1 < claudeArgs.Count);
        string settingsJson = claudeArgs[settingsIdx + 1];
        StringAssert.Contains(settingsJson, "\"CLAUDE_CODE_USE_FOUNDRY\":\"0\"");
        StringAssert.Contains(settingsJson, "http://127.0.0.1:19900/compat/anthropic/p1");
        Assert.IsFalse(settingsJson.Contains("secret-token-value", StringComparison.Ordinal));
        CollectionAssert.Contains(piArgs.ToList(), "--provider");
        CollectionAssert.Contains(piArgs.ToList(), "peony");
        CollectionAssert.Contains(piArgs.ToList(), "gpt-6.1-sol");
    }

    [TestMethod]
    public async Task ClaudeCodeEnvironmentStrategy_MapsAllSlotsAndRoutesCrossProviderRoleModelsAsync()
    {
        // Arrange
        ModelProviderConfig primary = new(
            "prov-primary",
            "Azure Main",
            ModelApiFormat.OpenAIResponses,
            "https://example.services.ai.azure.com/",
            "gpt-6.1-sol",
            true,
            DateTimeOffset.UtcNow)
        {
            EndpointType = ModelEndpointType.Azure,
        };
        ModelProviderConfig auxiliary = new(
            "prov-ollama",
            "Local Ollama",
            ModelApiFormat.OpenAIChatCompletions,
            "http://127.0.0.1:11434/v1",
            "llama3.2:latest",
            true,
            DateTimeOffset.UtcNow);
        InMemoryModelSecretStore secrets = new();
        HostRuntimeEndpoint endpoint = new("http://127.0.0.1:19900", "host-secret");
        StubModelProviderRepository store = new([primary, auxiliary]);
        ClaudeCodeEnvironmentStrategy strategy = new(secrets, endpoint, store);

        AgentRunRequest defaultRequest = new(Guid.CreateVersion7(), "/tmp", "hi", AgentExecutionMode.PlanOnly, primary.Id, "gpt-6.1-sol");
        AgentRunRequest splitRequest = new(Guid.CreateVersion7(), "/tmp", "hi", AgentExecutionMode.PlanOnly, primary.Id, "gpt-6.1-sol")
        {
            RoleModels = new Dictionary<string, AgentModelTarget>(StringComparer.Ordinal)
            {
                [AgentModelRoles.Auxiliary] = new(auxiliary.Id, "llama3.2:latest"),
                [AgentModelRoles.Subagent] = new(primary.Id, "gpt-6.1-sol"),
            },
        };

        // Act
        IReadOnlyDictionary<string, string>? defaultEnv = await strategy.BuildEnvironmentAsync(primary, defaultRequest).ConfigureAwait(false);
        IReadOnlyDictionary<string, string>? splitEnv = await strategy.BuildEnvironmentAsync(primary, splitRequest).ConfigureAwait(false);

        // Assert: default syncs all 6 Claude Code slots to primary model
        Assert.IsNotNull(defaultEnv);
        Assert.AreEqual("gpt-6.1-sol", defaultEnv["ANTHROPIC_MODEL"]);
        Assert.AreEqual("gpt-6.1-sol", defaultEnv["ANTHROPIC_SMALL_FAST_MODEL"]);
        Assert.AreEqual("gpt-6.1-sol", defaultEnv["ANTHROPIC_DEFAULT_HAIKU_MODEL"]);
        Assert.AreEqual("gpt-6.1-sol", defaultEnv["ANTHROPIC_DEFAULT_SONNET_MODEL"]);
        Assert.AreEqual("gpt-6.1-sol", defaultEnv["ANTHROPIC_DEFAULT_OPUS_MODEL"]);
        Assert.AreEqual("gpt-6.1-sol", defaultEnv["CLAUDE_CODE_SUBAGENT_MODEL"]);

        // Assert: cross-provider auxiliary role is encoded with peony-route and preserves colon in model name
        Assert.IsNotNull(splitEnv);
        string routedAux = splitEnv["ANTHROPIC_SMALL_FAST_MODEL"];
        Assert.AreEqual(routedAux, splitEnv["ANTHROPIC_DEFAULT_HAIKU_MODEL"]);
        Assert.IsTrue(AnthropicBridgeModelRoute.TryParse(routedAux, out string parsedProviderId, out string parsedModelId));
        Assert.AreEqual("prov-ollama", parsedProviderId);
        Assert.AreEqual("llama3.2:latest", parsedModelId);
        Assert.AreEqual("gpt-6.1-sol", splitEnv["CLAUDE_CODE_SUBAGENT_MODEL"]);

        // Assert: ClaudeCodeAgentAdapter forwards all non-secret slot overrides into --settings
        AgentRunRequest adapterRequest = splitRequest with { EnvironmentVariables = splitEnv };
        List<string> args = ClaudeCodeAgentAdapter.BuildArguments(adapterRequest).ToList();
        int idx = args.IndexOf("--settings");
        Assert.IsTrue(idx >= 0 && idx + 1 < args.Count);
        string settingsJson = args[idx + 1];
        StringAssert.Contains(settingsJson, "ANTHROPIC_SMALL_FAST_MODEL");
        StringAssert.Contains(settingsJson, "ANTHROPIC_DEFAULT_HAIKU_MODEL");
        StringAssert.Contains(settingsJson, "CLAUDE_CODE_SUBAGENT_MODEL");
        Assert.IsFalse(settingsJson.Contains("host-secret", StringComparison.Ordinal));

        // Assert: IRuntimeModelCatalogProvider metadata declares role support for Claude Code only
        ExternalProcessRunner runner = new(new DefaultExecutableLocator());
        IRuntimeModelCatalogProvider claudeCatalog = new ClaudeCodeAgentAdapter(runner);
        IRuntimeModelCatalogProvider piCatalog = new PiAgentAdapter(runner);
        CollectionAssert.AreEqual(new[] { AgentModelRoles.Auxiliary, AgentModelRoles.Subagent }, claudeCatalog.SupportedModelRoles.ToArray());
        Assert.HasCount(0, piCatalog.SupportedModelRoles);
    }

    [TestMethod]
    public void RuntimeModelParsers_ExtractCodexAndClaudeNativeModels()
    {
        // Arrange
        using JsonDocument codexDoc = JsonDocument.Parse("""
        {
          "data": [
            {
              "id": "gpt-6.1-sol",
              "displayName": "Azure - GPT-6.1-Sol",
              "supportedReasoningEfforts": [
                { "reasoningEffort": "low" },
                { "reasoningEffort": "high" },
                { "reasoningEffort": "xhigh" }
              ],
              "defaultReasoningEffort": "medium"
            }
          ]
        }
        """);
        string claudeSettings = """
        {
          "model": "opus",
          "env": {
            "ANTHROPIC_DEFAULT_OPUS_MODEL": "claude-opus-5-1",
            "ANTHROPIC_DEFAULT_SONNET_MODEL": "claude-sonnet-5-5-1"
          }
        }
        """;

        // Act
        IReadOnlyList<AgentRuntimeModelInfo> codexModels = CodexAgentAdapter.ParseModelListResult(codexDoc.RootElement);
        IReadOnlyList<AgentRuntimeModelInfo> claudeModels = ClaudeCodeAgentAdapter.ParseSettingsModels(claudeSettings);

        // Assert
        Assert.HasCount(1, codexModels);
        Assert.AreEqual("gpt-6.1-sol", codexModels[0].Id);
        Assert.AreEqual("Azure - GPT-6.1-Sol", codexModels[0].DisplayName);
        Assert.IsNotNull(codexModels[0].SupportedReasoningEfforts);
        CollectionAssert.Contains(codexModels[0].SupportedReasoningEfforts!.ToList(), AgentReasoningEffort.ExtraHigh);
        Assert.AreEqual(AgentReasoningEffort.Medium, codexModels[0].DefaultReasoningEffort);

        Assert.HasCount(3, claudeModels);
        Assert.AreEqual("opus", claudeModels[0].Id);
        Assert.AreEqual("claude-opus-5-1", claudeModels[1].Id);
        Assert.AreEqual("claude-sonnet-5-5-1", claudeModels[2].Id);
    }

    [TestMethod]
    public void ReasoningEffortPolicy_HidesSliderForNonReasoningModelsAndMapsByFormat()
    {
        // Arrange
        DateTimeOffset now = DateTimeOffset.UtcNow;
        ModelProviderConfig gpt4o = new("p1", "OpenAI", ModelApiFormat.OpenAIChatCompletions, null, "gpt-4o", true, now) { EndpointType = ModelEndpointType.OpenAI };
        ModelProviderConfig deepseekChat = new("p2", "DeepSeek", ModelApiFormat.OpenAIChatCompletions, null, "deepseek-chat", true, now) { EndpointType = ModelEndpointType.DeepSeek };
        ModelProviderConfig claude = new("p3", "Anthropic", ModelApiFormat.AnthropicMessages, null, "claude-sonnet-4-5", true, now) { EndpointType = ModelEndpointType.Anthropic };
        ModelProviderConfig gemini = new("p4", "Google", ModelApiFormat.GeminiGenerateContent, null, "gemini-2.5-pro", true, now) { EndpointType = ModelEndpointType.Google };
        ModelProviderConfig azureReasoning = new("p5", "Azure", ModelApiFormat.OpenAIResponses, "https://example.services.ai.azure.com/", "gpt-6.1-sol", true, now) { EndpointType = ModelEndpointType.Azure };
        using JsonDocument codexNonReasoning = JsonDocument.Parse("""{"data":[{"id":"plain-model","supportedReasoningEfforts":[]}]}""");

        // Act
        IReadOnlyList<AgentRuntimeModelInfo> codexParsed = CodexAgentAdapter.ParseModelListResult(codexNonReasoning.RootElement);

        // Assert
        Assert.HasCount(0, gpt4o.SupportedReasoningEfforts);
        Assert.HasCount(0, deepseekChat.SupportedReasoningEfforts);
        Assert.HasCount(4, claude.SupportedReasoningEfforts);
        Assert.HasCount(4, gemini.SupportedReasoningEfforts);
        Assert.HasCount(5, azureReasoning.SupportedReasoningEfforts);
        Assert.IsNotNull(codexParsed[0].SupportedReasoningEfforts);
        Assert.HasCount(0, codexParsed[0].SupportedReasoningEfforts!);
    }

    [TestMethod]
    public void ExternalProcessRunner_WrapsWindowsBatchScriptsThroughCmd()
    {
        // Arrange
        const string BatchPath = @"C:\Users\Test User\AppData\Roaming\npm\codex.cmd";
        const string ExePath = @"C:\Program Files\Git\cmd\git.exe";

        // Act
        System.Diagnostics.ProcessStartInfo cmdStart = ExternalProcessRunner.BuildStartInfo(
            BatchPath,
            ["app-server", "--settings", "{\"env\":{\"A\":\"1\"}}"],
            workingDirectory: null,
            environmentVariables: null,
            redirectStandardInput: true,
            isWindows: true);
        System.Diagnostics.ProcessStartInfo exeStart = ExternalProcessRunner.BuildStartInfo(
            ExePath,
            ["--version"],
            workingDirectory: null,
            environmentVariables: null,
            redirectStandardInput: false,
            isWindows: true);
        System.Diagnostics.ProcessStartInfo unixStart = ExternalProcessRunner.BuildStartInfo(
            "/opt/homebrew/bin/codex",
            ["app-server"],
            workingDirectory: null,
            environmentVariables: null,
            redirectStandardInput: true,
            isWindows: false);

        // Assert
        Assert.IsTrue(cmdStart.FileName.EndsWith("cmd.exe", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("/d /s /c \"", cmdStart.Arguments);
        StringAssert.Contains(cmdStart.Arguments, BatchPath);
        StringAssert.Contains(cmdStart.Arguments, "\"app-server\"");
        StringAssert.Contains(cmdStart.Arguments, "\\\"env\\\"");
        Assert.AreEqual(0, cmdStart.ArgumentList.Count);

        Assert.AreEqual(ExePath, exeStart.FileName);
        Assert.HasCount(1, exeStart.ArgumentList);
        Assert.AreEqual("--version", exeStart.ArgumentList[0]);

        Assert.AreEqual("/opt/homebrew/bin/codex", unixStart.FileName);
        Assert.HasCount(1, unixStart.ArgumentList);
    }

    [TestMethod]
    public async Task AgentService_DoesNotCacheEmptyOrFailedRuntimeModelProbeAsync()
    {
        // Arrange
        FlakyRuntimeModelAdapter adapter = new();
        AgentRegistry registry = new([adapter]);
        AgentService service = new(
            new StubUserDefinedAgentRepository(),
            registry,
            new AgentRuntimeInstaller());

        // Act: 1st call throws, 2nd call returns real model, 3rd call hits cache
        AgentModelCatalog first = await service.GetModelCatalogAsync("flaky-agent").ConfigureAwait(false);
        AgentModelCatalog second = await service.GetModelCatalogAsync("flaky-agent").ConfigureAwait(false);
        AgentModelCatalog third = await service.GetModelCatalogAsync("flaky-agent").ConfigureAwait(false);

        // Assert
        Assert.HasCount(0, first.RuntimeModels);
        Assert.HasCount(1, second.RuntimeModels);
        Assert.AreEqual("model-v1", second.RuntimeModels[0].Id);
        Assert.HasCount(1, third.RuntimeModels);
        Assert.AreEqual(2, adapter.Calls);
    }

    [TestMethod]
    public async Task AgentRuntimeInstaller_SupportsCustomExecutablePathsAndExpandedFallbackDirsAsync()
    {
        // Arrange
        IReadOnlyList<string> winDirs = DefaultExecutableLocator.GetFallbackSearchDirectories(isWindows: true, @"C:\Users\alice");
        IReadOnlyList<string> unixDirs = DefaultExecutableLocator.GetFallbackSearchDirectories(isWindows: false, "/Users/alice");

        string tempFile = Path.Combine(Path.GetTempPath(), $"peony-custom-cli-{Guid.CreateVersion7():N}");
        await File.WriteAllTextAsync(tempFile, "stub").ConfigureAwait(false);
        try
        {
            DefaultExecutableLocator locator = new();
            ExternalProcessRunner runner = new(locator);
            AgentRuntimeInstaller installer = new(processRunner: runner);

            // Act
            OperationResult<(string? CustomPath, string? ResolvedPath)> missing = await installer
                .SetCustomExecutablePathAsync("codex", Path.Combine(Path.GetTempPath(), "definitely-missing-cli"))
                .ConfigureAwait(false);
            OperationResult<(string? CustomPath, string? ResolvedPath)> unsupported = await installer
                .SetCustomExecutablePathAsync("peony", tempFile)
                .ConfigureAwait(false);
            OperationResult<(string? CustomPath, string? ResolvedPath)> pinned = await installer
                .SetCustomExecutablePathAsync("codex", tempFile)
                .ConfigureAwait(false);
            string resolvedWhilePinned = locator.Resolve("codex");
            OperationResult<(string? CustomPath, string? ResolvedPath)> cleared = await installer
                .SetCustomExecutablePathAsync("codex", null)
                .ConfigureAwait(false);

            // Assert
            Assert.IsTrue(winDirs.Any(static d => d.Contains("scoop", StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(winDirs.Any(static d => d.Contains(".volta", StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(winDirs.Any(static d => d.Contains(".bun", StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(unixDirs.Any(static d => d.Contains(".volta", StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(unixDirs.Any(static d => d.Contains(".bun", StringComparison.OrdinalIgnoreCase)));

            Assert.AreEqual(PeonyErrors.AgentExecutableNotFound.Code, missing.Error?.Code);
            Assert.AreEqual(PeonyErrors.AgentExecutableUnsupported.Code, unsupported.Error?.Code);
            Assert.IsNull(pinned.Error);
            Assert.AreEqual(tempFile, pinned.Value.CustomPath);
            Assert.AreEqual(tempFile, pinned.Value.ResolvedPath);
            Assert.AreEqual(tempFile, resolvedWhilePinned);

            Assert.IsNull(cleared.Error);
            Assert.IsNull(cleared.Value.CustomPath);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    private sealed class FlakyRuntimeModelAdapter : IAgentAdapter, IRuntimeModelCatalogProvider
    {
        public int Calls { get; private set; }

        public AgentDescriptor Descriptor { get; } = new(
            "flaky-agent",
            "Flaky Agent",
            "Test",
            AgentOrigin.External,
            "#123456",
            new AgentCapabilities(true, true, true, false));

        public AgentModelSelectionPolicy ModelSelectionPolicy => AgentModelSelectionPolicy.RuntimeOrPeony;

        public IReadOnlyList<AgentReasoningEffort> DefaultReasoningEfforts => [AgentReasoningEffort.Low, AgentReasoningEffort.High];

        public Task<AgentAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AgentAvailability(true, "1.0.0", "Ready"));

        public Task<IReadOnlyList<AgentRuntimeModelInfo>> ListRuntimeModelsAsync(CancellationToken cancellationToken = default)
        {
            this.Calls++;
            if (this.Calls == 1)
            {
                throw new InvalidOperationException("Simulated transient probe failure");
            }

            return Task.FromResult<IReadOnlyList<AgentRuntimeModelInfo>>([new("model-v1", "Model V1")]);
        }

        public async IAsyncEnumerable<AgentRunEvent> RunAsync(
            AgentRunRequest request,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield return new RunCompletedEvent("ok");
        }
    }

    private sealed class StubUserDefinedAgentRepository : IUserDefinedAgentRepository
    {
        public Task<IReadOnlyList<UserDefinedAgent>> ListUserDefinedAgentsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<UserDefinedAgent>>([]);

        public Task<UserDefinedAgent> UpsertUserDefinedAgentAsync(UserDefinedAgent agent, CancellationToken cancellationToken = default) =>
            Task.FromResult(agent);

        public Task<bool> DeleteUserDefinedAgentAsync(string id, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private sealed class StubModelProviderRepository(IReadOnlyList<ModelProviderConfig> providers) : IModelProviderRepository
    {
        public Task<IReadOnlyList<ModelProviderConfig>> ListModelProvidersAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(providers);

        public Task<ModelProviderConfig> UpsertModelProviderAsync(ModelProviderConfig provider, CancellationToken cancellationToken = default) =>
            Task.FromResult(provider);

        public Task<bool> DeleteModelProviderAsync(string providerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }
}
