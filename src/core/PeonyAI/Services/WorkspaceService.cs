// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PeonyAI;

/// <summary>
/// 管理工作空间设置、用户身份和目录。
/// </summary>
/// <param name="profiles">用户身份仓储。</param>
/// <param name="folders">文件夹仓储。</param>
/// <param name="settings">应用设置存储。</param>
/// <param name="logger">记录身份和默认工作空间变更。</param>
/// <param name="fallbackWorkspacePath">未设置或已失效时的系统内置默认工作区路径；为空时不自动回退。</param>
public sealed class WorkspaceService(
    IProfileRepository profiles,
    IFolderRepository folders,
    IAppSettingsStore settings,
    ILogger<WorkspaceService> logger,
    string? fallbackWorkspacePath = null) : IDisposable
{
    private readonly SemaphoreSlim _profileUpdateLock = new(1, 1);
    private readonly string? _fallbackWorkspacePath = string.IsNullOrWhiteSpace(fallbackWorkspacePath)
        ? null
        : Path.GetFullPath(fallbackWorkspacePath.Trim());

    /// <summary>
    /// 创建不输出运行日志的工作空间服务。
    /// </summary>
    /// <param name="profiles">用户身份仓储。</param>
    /// <param name="folders">文件夹仓储。</param>
    /// <param name="settings">应用设置存储。</param>
    /// <param name="fallbackWorkspacePath">未设置或已失效时的系统内置默认工作区路径；为空时不自动回退。</param>
    public WorkspaceService(
        IProfileRepository profiles,
        IFolderRepository folders,
        IAppSettingsStore settings,
        string? fallbackWorkspacePath = null)
        : this(profiles, folders, settings, NullLogger<WorkspaceService>.Instance, fallbackWorkspacePath)
    {
    }

    /// <inheritdoc cref="IProfileRepository.ListProfilesAsync" />
    public Task<IReadOnlyList<UserProfile>> ListProfilesAsync(CancellationToken cancellationToken = default) =>
        profiles.ListProfilesAsync(cancellationToken);

    /// <summary>
    /// 保存用户身份信息。
    /// </summary>
    /// <param name="id">身份编号。</param>
    /// <param name="profile">身份信息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的身份信息。</returns>
    /// <remarks>把这个身份设为当前使用时，会自动停用其他正在使用的身份；保存未启用的身份不会影响当前使用的身份。</remarks>
    public async Task<UserProfile> UpdateProfileAsync(string id, UserProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        await this._profileUpdateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            UserProfile updated = profile with { Id = id, UpdatedAt = DateTimeOffset.UtcNow };
            List<UserProfile> changes = [];
            if (updated.IsActive)
            {
                IReadOnlyList<UserProfile> existing = await profiles.ListProfilesAsync(cancellationToken).ConfigureAwait(false);
                changes.AddRange(existing.Where(item => item.IsActive && item.Id != id).Select(item => item with { IsActive = false }));
            }

            changes.Add(updated);
            IReadOnlyList<UserProfile> saved = await profiles.UpsertProfilesAsync(changes, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Profile {ProfileId} was saved; active: {IsActive}.", id, updated.IsActive);
            return saved[^1];
        }
        finally
        {
            this._profileUpdateLock.Release();
        }
    }

    /// <summary>
    /// 查找当前仍可正常访问的默认工作空间文件夹；未配置或原目录不可用且配置了内置路径时，自动初始化并返回内置默认工作区。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>可用的默认文件夹；未配置内置回退路径且当前设置不可用时返回 <see langword="null"/>。</returns>
    /// <remarks>如果数据库里的原记录已被删除，但设置里保存的本地路径仍存在，会自动重新登记该文件夹。</remarks>
    public async Task<FolderInfo?> GetDefaultWorkspaceAsync(CancellationToken cancellationToken = default)
    {
        string? raw = await settings.GetSettingAsync("default_workspace", cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                JsonElement root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    string? folderIdStr = root.TryGetProperty("folderId", out JsonElement idProp) && idProp.ValueKind == JsonValueKind.String
                        ? idProp.GetString()
                        : null;
                    if (Guid.TryParse(folderIdStr, out Guid folderId))
                    {
                        FolderInfo? folder = await folders.GetFolderAsync(folderId, cancellationToken).ConfigureAwait(false);
                        if (folder is not null && Directory.Exists(folder.Path))
                        {
                            return folder;
                        }
                    }

                    string? savedPath = root.TryGetProperty("path", out JsonElement pathProp) && pathProp.ValueKind == JsonValueKind.String
                        ? pathProp.GetString()
                        : null;
                    if (!string.IsNullOrWhiteSpace(savedPath) && Directory.Exists(savedPath))
                    {
                        return await this.SaveFolderAsync(savedPath, null, cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            catch (JsonException)
            {
                // 设置内容损坏时继续尝试回退到内置默认工作区。
            }
        }

        if (this._fallbackWorkspacePath is null)
        {
            return null;
        }

        Directory.CreateDirectory(this._fallbackWorkspacePath);
        FolderInfo fallback = await this.SaveFolderAsync(this._fallbackWorkspacePath, null, cancellationToken).ConfigureAwait(false);
        string fallbackPayload = JsonSerializer.Serialize(new { folderId = fallback.Id.ToString("D"), path = fallback.Path });
        await settings.SetSettingAsync("default_workspace", fallbackPayload, cancellationToken).ConfigureAwait(false);
        return fallback;
    }

    /// <summary>
    /// 修改默认工作空间文件夹（默认工作区不允许删除或清空）。
    /// </summary>
    /// <param name="path">本机已有文件夹路径；为空时返回参数错误。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>设置成功时返回文件夹信息，路径为空或不存在时返回失败原因。</returns>
    /// <remarks>会先登记文件夹再保存默认设置；如果后一步保存失败，前面已登记的文件夹记录不会被撤销。</remarks>
    public async Task<OperationResult<FolderInfo>> SetDefaultWorkspaceAsync(string? path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new(null, PeonyErrors.FolderPathRequired);
        }

        string fullPath = Path.GetFullPath(path.Trim());
        if (!Directory.Exists(fullPath))
        {
            return new(null, PeonyErrors.DirectoryNotFound);
        }

        FolderInfo folder = await this.SaveFolderAsync(fullPath, null, cancellationToken).ConfigureAwait(false);
        string payload = JsonSerializer.Serialize(new { folderId = folder.Id.ToString("D"), path = folder.Path });
        await settings.SetSettingAsync("default_workspace", payload, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Folder {FolderId} was set as the default workspace.", folder.Id);
        return new(folder);
    }

    /// <inheritdoc cref="IFolderRepository.ListFoldersAsync" />
    public Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default) =>
        folders.ListFoldersAsync(cancellationToken);

    /// <summary>
    /// 登记一个本机已存在的文件夹。
    /// </summary>
    /// <param name="path">文件夹路径。</param>
    /// <param name="name">显示名称；未填写时默认使用文件夹本身的名称。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>登记成功返回文件夹信息，文件夹不存在时返回失败原因。</returns>
    public async Task<OperationResult<FolderInfo>> CreateFolderAsync(string path, string? name, CancellationToken cancellationToken = default)
    {
        string fullPath = Path.GetFullPath(path);
        if (!Directory.Exists(fullPath))
        {
            return new(null, PeonyErrors.DirectoryNotFound);
        }

        return new(await this.SaveFolderAsync(fullPath, name, cancellationToken).ConfigureAwait(false));
    }

    private Task<FolderInfo> SaveFolderAsync(string path, string? name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = Path.GetFullPath(path);
        string displayName = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(Path.TrimEndingDirectorySeparator(fullPath)) : name.Trim();
        return folders.UpsertFolderAsync(fullPath, string.IsNullOrWhiteSpace(displayName) ? fullPath : displayName, cancellationToken);
    }

    /// <inheritdoc cref="IFolderRepository.DeleteFolderAsync" />
    public Task<bool> DeleteFolderAsync(Guid id, CancellationToken cancellationToken = default) =>
        folders.DeleteFolderAsync(id, cancellationToken);

    private static readonly HashSet<string> ignoredBrowseDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".hg",
        ".svn",
        "node_modules",
        "bin",
        "obj",
        ".vs",
        ".idea",
        "dist",
        "out",
        "release",
        "__pycache__",
        ".venv",
    };

    /// <summary>
    /// 列出指定文件夹及子目录中的相对路径文件列表（自动跳过常见构建与依赖目录，供对话 `@` 引用使用）。
    /// </summary>
    /// <param name="id">文件夹编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按相对路径排序、最多 300 个文件；文件夹不存在或已被移除时返回 <see langword="null"/>。</returns>
    public async Task<IReadOnlyList<string>?> ListFilesAsync(Guid id, CancellationToken cancellationToken = default)
    {
        FolderInfo? folder = await folders.GetFolderAsync(id, cancellationToken).ConfigureAwait(false);
        if (folder is null || !Directory.Exists(folder.Path))
        {
            return null;
        }

        const int MaxFiles = 300;
        const int MaxDepth = 4;
        List<string> results = [];
        Queue<(string Dir, int Depth)> pending = new();
        pending.Enqueue((folder.Path, 0));

        while (pending.Count > 0 && results.Count < MaxFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string currentDir, int depth) = pending.Dequeue();

            try
            {
                foreach (string file in Directory.EnumerateFiles(currentDir, "*", SearchOption.TopDirectoryOnly))
                {
                    string relative = Path.GetRelativePath(folder.Path, file).Replace('\\', '/');
                    results.Add(relative);
                    if (results.Count >= MaxFiles)
                    {
                        break;
                    }
                }

                if (depth < MaxDepth && results.Count < MaxFiles)
                {
                    foreach (string subDir in Directory.EnumerateDirectories(currentDir, "*", SearchOption.TopDirectoryOnly))
                    {
                        string name = Path.GetFileName(subDir);
                        if (!ignoredBrowseDirectories.Contains(name))
                        {
                            pending.Enqueue((subDir, depth + 1));
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Skip inaccessible subdirectories.
            }
        }

        results.Sort(StringComparer.OrdinalIgnoreCase);
        return results;
    }

    /// <summary>
    /// 释放身份更新所使用的并发锁资源。
    /// </summary>
    public void Dispose() => this._profileUpdateLock.Dispose();
}
