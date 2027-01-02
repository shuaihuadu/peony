// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// Google Antigravity CLI（agy）官方安装脚本与远端 Manifest 版本检查策略。
/// </summary>
/// <param name="processRunner">外部进程运行器。</param>
/// <param name="httpClientFactory">可选的 HTTP 客户端工厂。</param>
public sealed class AntigravityRuntimeInstallerStrategy(
    IExternalProcessRunner processRunner,
    IHttpClientFactory? httpClientFactory = null) : IIntegratedAgentInstaller
{
    private static readonly TimeSpan installTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan manifestRequestTimeout = TimeSpan.FromSeconds(4);

    /// <inheritdoc />
    public bool CanHandle(IntegratedAgentPackageDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return string.Equals(descriptor.InstallKind, "antigravity-script", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public async Task<(IntegratedAgentInstallResult Result, string? InstalledExecutablePath)> InstallAsync(
        IntegratedAgentPackageDescriptor descriptor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        string command;
        string[] args;
        string displayCommand;

        if (OperatingSystem.IsWindows())
        {
            displayCommand = "irm https://antigravity.google/cli/install.ps1 | iex";
            command = "powershell";
            args = ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", displayCommand];
        }
        else
        {
            displayCommand = "curl -fsSL https://antigravity.google/cli/install.sh | bash";
            command = "/bin/bash";
            args = ["-c", displayCommand];
        }

        string? existingBinary = this.ResolveExistingBinary(descriptor.ExecutableName);
        string? backupBinary = null;

        try
        {
            // 官方安装脚本在检测到已有 agy 二进制时会直接退出 0 而不覆盖，
            // 因此升级前先将旧文件临时移到备份位置，安装失败时再自动还原。
            if (!string.IsNullOrWhiteSpace(existingBinary) && File.Exists(existingBinary))
            {
                backupBinary = $"{existingBinary}.peony-backup-{Guid.CreateVersion7():N}";
                File.Move(existingBinary, backupBinary);
            }

            ProcessExecutionResult exec = await processRunner.RunAsync(
                command,
                args,
                workingDirectory: null,
                environmentVariables: null,
                timeout: installTimeout,
                cancellationToken).ConfigureAwait(false);

            if (exec.TimedOut)
            {
                RestoreBackupIfNeeded(existingBinary, backupBinary);
                return (new IntegratedAgentInstallResult(false, descriptor.AgentId, "安装超时（超过 3 分钟），请检查网络连接或手动运行安装命令。", displayCommand), null);
            }

            string combined = string.Join(
                Environment.NewLine,
                new[] { exec.StandardOutput.Trim(), exec.StandardError.Trim() }.Where(static s => !string.IsNullOrWhiteSpace(s)));
            string tail = combined.Length > 600 ? combined[^600..] : combined;

            string? installedBinary = this.ResolveExistingBinary(descriptor.ExecutableName) ?? existingBinary;
            bool binaryPresent = !string.IsNullOrWhiteSpace(installedBinary) && File.Exists(installedBinary);

            if (exec.ExitCode == 0 && (backupBinary is null || binaryPresent))
            {
                TryDeleteFile(backupBinary);
                return (
                    new IntegratedAgentInstallResult(true, descriptor.AgentId, "已安装或更新 Google Antigravity CLI（agy）。", displayCommand, tail),
                    binaryPresent ? installedBinary : null);
            }

            RestoreBackupIfNeeded(existingBinary, backupBinary);
            string reason = exec.ExitCode == 0
                ? "安装脚本已结束，但未找到新的 agy 可执行文件，已恢复原有版本。"
                : string.IsNullOrWhiteSpace(tail) ? $"安装脚本退出码为 {exec.ExitCode}。" : tail;
            return (new IntegratedAgentInstallResult(false, descriptor.AgentId, $"安装失败：{reason}", displayCommand, tail), null);
        }
        catch (OperationCanceledException)
        {
            RestoreBackupIfNeeded(existingBinary, backupBinary);
            throw;
        }
        catch (Exception ex)
        {
            RestoreBackupIfNeeded(existingBinary, backupBinary);
            return (new IntegratedAgentInstallResult(false, descriptor.AgentId, $"无法执行官方安装脚本：{ex.Message}", displayCommand), null);
        }
    }

    private string? ResolveExistingBinary(string? executableName)
    {
        string name = string.IsNullOrWhiteSpace(executableName) ? "agy" : executableName;
        string resolved = processRunner.ExecutableLocator.Resolve(name);
        if (Path.IsPathRooted(resolved) && File.Exists(resolved))
        {
            return resolved;
        }

        if (!OperatingSystem.IsWindows())
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(home))
            {
                string defaultPath = Path.Combine(home, ".local", "bin", name);
                if (File.Exists(defaultPath))
                {
                    return defaultPath;
                }
            }
        }

        return null;
    }

    private static void RestoreBackupIfNeeded(string? targetPath, string? backupPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath) || string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
        {
            return;
        }

        try
        {
            if (File.Exists(targetPath))
            {
                File.Delete(backupPath);
            }
            else
            {
                File.Move(backupPath, targetPath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <inheritdoc />
    public async Task<string?> FetchLatestVersionAsync(
        IntegratedAgentPackageDescriptor descriptor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        string os = OperatingSystem.IsMacOS() ? "darwin" : OperatingSystem.IsWindows() ? "win32" : "linux";
        string arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        string manifestUrl = $"https://antigravity-cli-auto-updater-974169037036.us-central1.run.app/manifests/{os}_{arch}.json";

        try
        {
            using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(manifestRequestTimeout);

            using HttpClient? fallbackClient = httpClientFactory is null ? new HttpClient() : null;
            HttpClient client = httpClientFactory?.CreateClient("npm-registry") ?? fallbackClient!;
            using HttpResponseMessage response = await client.GetAsync(new Uri(manifestUrl), timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using JsonDocument doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutCts.Token).ConfigureAwait(false);
            return doc.RootElement.TryGetProperty("version", out JsonElement verProp) ? verProp.GetString() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
