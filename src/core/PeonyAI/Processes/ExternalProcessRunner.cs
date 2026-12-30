// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// <see cref="IExternalProcessRunner"/> 的默认实现，统一管理子进程启动、UTF-8 编码、超时、stderr 排空与进程树回收。
/// </summary>
/// <param name="executableLocator">可执行文件定位器。</param>
public sealed class ExternalProcessRunner(IExecutableLocator executableLocator) : IExternalProcessRunner
{
    /// <summary>
    /// 获取共享的默认进程运行器实例（供尚未注入容器的兼容静态入口使用）。
    /// </summary>
    public static ExternalProcessRunner Shared { get; } = new(DefaultExecutableLocator.Shared);

    /// <inheritdoc />
    public IExecutableLocator ExecutableLocator => executableLocator;

    /// <inheritdoc />
    public async Task<AgentAvailability> ProbeAsync(
        string commandName,
        string versionArguments,
        string missingMessage,
        CancellationToken cancellationToken = default)
    {
        string[] args = string.IsNullOrWhiteSpace(versionArguments)
            ? []
            : versionArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        try
        {
            ProcessExecutionResult result = await this.RunAsync(
                commandName,
                args,
                workingDirectory: null,
                environmentVariables: null,
                timeout: TimeSpan.FromSeconds(5),
                cancellationToken).ConfigureAwait(false);

            if (result.TimedOut || result.ExitCode != 0)
            {
                return new AgentAvailability(false, null, missingMessage);
            }

            string raw = !string.IsNullOrWhiteSpace(result.StandardOutput)
                ? result.StandardOutput
                : result.StandardError;
            string version = raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "installed";
            return new AgentAvailability(true, version, "Ready");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return new AgentAvailability(false, null, missingMessage);
        }
    }

    /// <inheritdoc />
    public async Task<ProcessExecutionResult> RunAsync(
        string commandName,
        IReadOnlyList<string> arguments,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string>? environmentVariables = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        string executable = executableLocator.Resolve(commandName);
        ProcessStartInfo startInfo = BuildStartInfo(
            executable,
            arguments,
            workingDirectory,
            environmentVariables,
            redirectStandardInput: false);

        using Process? process = Process.Start(startInfo);
        if (process is null)
        {
            return new ProcessExecutionResult(-1, string.Empty, $"Failed to start process '{commandName}'.");
        }

        using CancellationTokenSource? timeoutCts = timeout.HasValue
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : null;
        if (timeout.HasValue)
        {
            timeoutCts!.CancelAfter(timeout.Value);
        }

        CancellationToken effectiveToken = timeoutCts?.Token ?? cancellationToken;
        await using CancellationTokenRegistration cancelRegistration = effectiveToken.Register(() => TryKillProcessTree(process));

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        bool timedOut = false;
        try
        {
            await process.WaitForExitAsync(effectiveToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeoutCts is not null && timeoutCts.IsCancellationRequested)
        {
            timedOut = true;
            TryKillProcessTree(process);
        }

        string stdout = await stdoutTask.ConfigureAwait(false);
        string stderr = await stderrTask.ConfigureAwait(false);
        int exitCode = timedOut || !process.HasExited ? -1 : process.ExitCode;
        return new ProcessExecutionResult(exitCode, stdout, stderr, timedOut);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<string> StreamLinesAsync(
        string commandName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        StringBuilder stderrBuffer,
        IReadOnlyDictionary<string, string>? environmentVariables = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(stderrBuffer);

        string executable = executableLocator.Resolve(commandName);
        ProcessStartInfo startInfo = BuildStartInfo(
            executable,
            arguments,
            workingDirectory,
            environmentVariables,
            redirectStandardInput: false);

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start external process '{commandName}'.");

        await using CancellationTokenRegistration cancelRegistration = cancellationToken.Register(() => TryKillProcessTree(process));

        Task stderrTask = Task.Run(
            async () =>
            {
                try
                {
                    string err = await process.StandardError.ReadToEndAsync(CancellationToken.None).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(err))
                    {
                        lock (stderrBuffer)
                        {
                            stderrBuffer.Append(err);
                        }
                    }
                }
                catch (Exception)
                {
                    // Ignore stderr drain failures during process teardown.
                }
            },
            CancellationToken.None);

        try
        {
            string? line;
            while ((line = await process.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false)) is not null)
            {
                yield return line;
            }

            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (!process.HasExited)
            {
                TryKillProcessTree(process);
            }

            await stderrTask.ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public IInteractiveProcessSession StartInteractive(
        string commandName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string>? environmentVariables = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        string executable = executableLocator.Resolve(commandName);
        ProcessStartInfo startInfo = BuildStartInfo(
            executable,
            arguments,
            workingDirectory,
            environmentVariables,
            redirectStandardInput: true);

        Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start interactive process '{commandName}'.");

        return new InteractiveProcessSession(process, cancellationToken);
    }

    /// <summary>
    /// 安全终止子进程及其派生进程树。
    /// </summary>
    /// <param name="process">目标进程。</param>
    public static void TryKillProcessTree(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception)
        {
            // Process may have already exited.
        }
    }

    private static ProcessStartInfo BuildStartInfo(
        string executable,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        IReadOnlyDictionary<string, string>? environmentVariables,
        bool redirectStandardInput) =>
        BuildStartInfo(
            executable,
            arguments,
            workingDirectory,
            environmentVariables,
            redirectStandardInput,
            OperatingSystem.IsWindows());

    internal static ProcessStartInfo BuildStartInfo(
        string executable,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        IReadOnlyDictionary<string, string>? environmentVariables,
        bool redirectStandardInput,
        bool isWindows)
    {
        ProcessStartInfo startInfo = new()
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = redirectStandardInput,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (isWindows && IsWindowsBatchScript(executable))
        {
            // Windows 下 UseShellExecute=false 无法可靠直接启动 npm 生成的 .cmd/.bat 脚本，需通过 cmd.exe /d /s /c 包装。
            string comspec = Environment.GetEnvironmentVariable("COMSPEC") is { Length: > 0 } envComspec
                ? envComspec
                : "cmd.exe";
            startInfo.FileName = comspec;
            startInfo.Arguments = BuildWindowsCmdArguments(executable, arguments);
        }
        else
        {
            startInfo.FileName = executable;
            foreach (string arg in arguments)
            {
                startInfo.ArgumentList.Add(arg);
            }
        }

        if (redirectStandardInput)
        {
            startInfo.StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        if (environmentVariables is not null)
        {
            foreach (KeyValuePair<string, string> pair in environmentVariables)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key))
                {
                    startInfo.Environment[pair.Key] = pair.Value;
                }
            }
        }

        return startInfo;
    }

    internal static bool IsWindowsBatchScript(string executable) =>
        executable.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
        || executable.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

    internal static string BuildWindowsCmdArguments(string executable, IReadOnlyList<string> arguments)
    {
        StringBuilder inner = new();
        inner.Append(QuoteWindowsCommandToken(executable));
        foreach (string arg in arguments)
        {
            inner.Append(' ');
            inner.Append(QuoteWindowsCommandToken(arg));
        }

        return $"/d /s /c \"{inner}\"";
    }

    private static string QuoteWindowsCommandToken(string token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return "\"\"";
        }

        StringBuilder sb = new(token.Length + 4);
        sb.Append('"');
        int backslashes = 0;
        foreach (char ch in token)
        {
            if (ch == '\\')
            {
                backslashes++;
            }
            else if (ch == '"')
            {
                sb.Append('\\', (backslashes * 2) + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }

                sb.Append(ch);
            }
        }

        if (backslashes > 0)
        {
            sb.Append('\\', backslashes * 2);
        }

        sb.Append('"');
        return sb.ToString();
    }
}
