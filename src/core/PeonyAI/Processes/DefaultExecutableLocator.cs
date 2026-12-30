// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 默认的跨平台可执行文件定位器，支持首选路径覆盖与常见用户目录回退扫描。
/// </summary>
public sealed class DefaultExecutableLocator : IExecutableLocator
{
    private readonly ConcurrentDictionary<string, string> _preferredExecutables = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 获取共享的默认定位器实例（供尚未注入容器的兼容静态入口使用）。
    /// </summary>
    public static DefaultExecutableLocator Shared { get; } = new();

    /// <inheritdoc />
    public void RegisterPreferred(string commandName, string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandName);
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        this._preferredExecutables[commandName.Trim()] = executablePath.Trim();
    }

    /// <inheritdoc />
    public void ClearPreferred(string commandName)
    {
        if (!string.IsNullOrWhiteSpace(commandName))
        {
            this._preferredExecutables.TryRemove(commandName.Trim(), out _);
        }
    }

    /// <inheritdoc />
    public string Resolve(string commandName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandName);
        if (Path.IsPathRooted(commandName) && File.Exists(commandName))
        {
            return commandName;
        }

        if (this._preferredExecutables.TryGetValue(commandName.Trim(), out string? preferredPath)
            && Path.IsPathRooted(preferredPath)
            && File.Exists(preferredPath))
        {
            return preferredPath;
        }

        List<string> searchDirs = [];
        string? envPath = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            searchDirs.AddRange(envPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        }

        string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        searchDirs.AddRange(GetFallbackSearchDirectories(OperatingSystem.IsWindows(), userHome));

        string[] extensions = OperatingSystem.IsWindows()
            ? [".exe", ".cmd", ".bat", ""]
            : [""];

        foreach (string dir in searchDirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                continue;
            }

            foreach (string ext in extensions)
            {
                string candidate = Path.Combine(dir.Trim(), commandName + ext);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return commandName;
    }

    internal static IReadOnlyList<string> GetFallbackSearchDirectories(bool isWindows, string? userHome)
    {
        List<string> dirs = [];

        void AddIfNonEmpty(string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                dirs.Add(value.Trim());
            }
        }

        AddIfNonEmpty(Environment.GetEnvironmentVariable("PNPM_HOME"));

        if (!isWindows)
        {
            dirs.Add("/opt/homebrew/bin");
            dirs.Add("/usr/local/bin");
            if (!string.IsNullOrWhiteSpace(userHome))
            {
                dirs.Add(Path.Combine(userHome, ".local", "bin"));
                dirs.Add(Path.Combine(userHome, ".npm-global", "bin"));
                dirs.Add(Path.Combine(userHome, ".volta", "bin"));
                dirs.Add(Path.Combine(userHome, ".bun", "bin"));
                dirs.Add(Path.Combine(userHome, ".pnpm-home"));
                dirs.Add(Path.Combine(userHome, "Library", "pnpm"));
                dirs.Add(Path.Combine(userHome, ".local", "share", "pnpm"));
                dirs.Add(Path.Combine(userHome, ".fnm", "current", "bin"));
                dirs.Add(Path.Combine(userHome, ".cargo", "bin"));

                // 兼容 macOS/Linux 桌面图标启动时未加载 shell rc 导致 nvm 目录不在 PATH 的场景。
                string nvmVersionsRoot = Path.Combine(userHome, ".nvm", "versions", "node");
                if (Directory.Exists(nvmVersionsRoot))
                {
                    try
                    {
                        foreach (string versionDir in Directory.EnumerateDirectories(nvmVersionsRoot)
                            .OrderByDescending(static d => d, StringComparer.OrdinalIgnoreCase))
                        {
                            dirs.Add(Path.Combine(versionDir, "bin"));
                        }
                    }
                    catch (Exception)
                    {
                        // Ignore inaccessible nvm directories.
                    }
                }
            }
        }
        else
        {
            AddIfNonEmpty(Environment.GetEnvironmentVariable("NVM_SYMLINK"));
            string? localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                dirs.Add(Path.Combine(localAppData, "pnpm"));
            }

            string? programFiles = Environment.GetEnvironmentVariable("ProgramFiles");
            if (!string.IsNullOrWhiteSpace(programFiles))
            {
                dirs.Add(Path.Combine(programFiles, "nodejs"));
            }

            if (!string.IsNullOrWhiteSpace(userHome))
            {
                dirs.Add(Path.Combine(userHome, "AppData", "Roaming", "npm"));
                dirs.Add(Path.Combine(userHome, "AppData", "Local", "pnpm"));
                dirs.Add(Path.Combine(userHome, ".local", "bin"));
                dirs.Add(Path.Combine(userHome, ".volta", "bin"));
                dirs.Add(Path.Combine(userHome, ".bun", "bin"));
                dirs.Add(Path.Combine(userHome, "scoop", "shims"));
                dirs.Add(Path.Combine(userHome, ".cargo", "bin"));
            }
        }

        return dirs;
    }
}
