// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Antigravity;

/// <summary>
/// 接入本机 Google Antigravity 智能体的适配器，通过 <c>agy acp</c> 命令支持流式对话、工具调用和权限确认。
/// </summary>
/// <param name="processRunner">用来启动和检查本机命令行程序的工具。</param>
/// <param name="jsonRpcClientFactory">用来与命令行子进程收发 JSON-RPC 消息的工厂。</param>
/// <param name="approvalPolicy">决定文件修改或命令执行前是否需要用户确认的规则。</param>
/// <param name="fileGuard">限制文件只在绑定文件夹内读写，并在改动前自动备份的保护服务。</param>
public sealed class AntigravityAgentAdapter(
    IExternalProcessRunner processRunner,
    IStdioJsonRpcClientFactory jsonRpcClientFactory,
    IApprovalPolicy approvalPolicy,
    IWorkspaceFileGuard fileGuard) : IAgentAdapter
{
    private static readonly AgentDescriptor descriptorInstance = new(
        "antigravity",
        "Google Antigravity",
        "Google Antigravity CLI（agy acp）本机运行时",
        AgentOrigin.External,
        "#0284c7",
        new AgentCapabilities(true, true, true, false));

    private static readonly AcpAgentOptions agentOptions = new(
        Id: descriptorInstance.Id,
        Name: descriptorInstance.DisplayName,
        Description: descriptorInstance.Description,
        AccentColor: descriptorInstance.AccentColor,
        Command: "agy",
        Arguments: ["acp"]);

    private readonly IExternalProcessRunner _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
    private readonly AcpAgentAdapter _acpAdapter = new(processRunner, jsonRpcClientFactory, approvalPolicy, fileGuard, agentOptions);

    /// <inheritdoc />
    public AgentDescriptor Descriptor => descriptorInstance;

    /// <inheritdoc />
    public Task<AgentAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        return this._processRunner.ProbeAsync(
            "agy",
            "--version",
            "安装 Google Antigravity CLI（`agy`）后即可启用此运行时。",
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
            yield return new RunFailedEvent("runtime_unavailable", availability.Message ?? "Google Antigravity CLI (`agy`) is not installed.");
            yield break;
        }

        await foreach (AgentRunEvent evt in this._acpAdapter.RunAsync(request, cancellationToken).ConfigureAwait(false))
        {
            if (evt is RunFailedEvent failed
                && failed.Message.Contains("Authentication required", StringComparison.OrdinalIgnoreCase))
            {
                yield return new RunFailedEvent(
                    failed.ErrorCode,
                    "Google Antigravity 尚未登录，请先在终端运行 `agy login` 完成登录后重试。");
                yield break;
            }

            yield return evt;
        }
    }
}
