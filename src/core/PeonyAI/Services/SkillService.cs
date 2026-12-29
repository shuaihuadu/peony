// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 管理本机技能目录的增删启停，以及技能文件的扫描和开关。
/// </summary>
/// <param name="store">保存本机技能目录列表的存储。</param>
/// <param name="scanner">扫描本地 <c>SKILL.md</c> 文件并管理启用状态的扫描器。</param>
public sealed class SkillService(ISkillPathRepository store, SkillDirectoryScanner scanner)
{
    /// <inheritdoc cref="SkillDirectoryScanner.ScanAsync" />
    public Task<IReadOnlyList<SkillDescriptor>> ScanAsync(CancellationToken cancellationToken = default) =>
        scanner.ScanAsync(cancellationToken);

    /// <inheritdoc cref="SkillDirectoryScanner.SetSkillEnabledAsync" />
    public Task SetEnabledAsync(string id, bool enabled, CancellationToken cancellationToken = default) =>
        scanner.SetSkillEnabledAsync(id, enabled, cancellationToken);

    /// <inheritdoc cref="ISkillPathRepository.ListSkillPathsAsync" />
    public Task<IReadOnlyList<SkillPathRecord>> ListPathsAsync(CancellationToken cancellationToken = default) =>
        store.ListSkillPathsAsync(cancellationToken);

    /// <inheritdoc cref="ISkillPathRepository.AddSkillPathAsync" />
    public Task<SkillPathRecord> AddPathAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return store.AddSkillPathAsync(path.Trim(), true, cancellationToken);
    }

    /// <inheritdoc cref="ISkillPathRepository.SetSkillPathEnabledAsync" />
    public Task<bool> SetPathEnabledAsync(string id, bool enabled, CancellationToken cancellationToken = default) =>
        store.SetSkillPathEnabledAsync(id, enabled, cancellationToken);

    /// <inheritdoc cref="ISkillPathRepository.DeleteSkillPathAsync" />
    public async Task<bool> DeletePathAsync(string id, CancellationToken cancellationToken = default)
    {
        // 内置技能目录只允许停用，不允许删除。
        IReadOnlyList<SkillPathRecord> paths = await store.ListSkillPathsAsync(cancellationToken).ConfigureAwait(false);
        if (paths.Any(path => path.Id == id && path.BuiltIn))
        {
            return false;
        }

        return await store.DeleteSkillPathAsync(id, cancellationToken).ConfigureAwait(false);
    }
}
