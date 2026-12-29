// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 负责读取任务产出的成果文件列表，并在严格校验路径安全后提供文本与 CSV 表格预览。
/// </summary>
/// <param name="tasks">任务记录存储。</param>
/// <param name="folders">已登记文件夹存储。</param>
/// <param name="events">任务事件存储。</param>
/// <param name="fileGuard">工作区路径安全校验服务。</param>
internal sealed class TaskArtifactReader(
    ITaskRepository tasks,
    IFolderRepository folders,
    ITaskEventStore events,
    IWorkspaceFileGuard fileGuard)
{
    private const int MaxPreviewBytes = 128 * 1024;
    private const int MaxCsvPreviewRows = 100;

    /// <summary>
    /// 列出指定任务在历史执行中产出的所有成果文件。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>成果文件列表；任务不存在时返回 <see langword="null"/>。</returns>
    internal async Task<IReadOnlyList<ArtifactInfo>?> ListAsync(Guid id, CancellationToken cancellationToken = default)
    {
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return null;
        }

        IReadOnlyList<TaskEventRecord> history = await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
        TaskConversationSnapshot snapshot = TaskConversationSnapshot.Project(history, task.FolderId);
        return snapshot.Artifacts.Select(static item => item.Artifact).ToArray();
    }

    /// <summary>
    /// 在成果产生时所属的工作文件夹中定位文件，并按需读取应用内预览内容。
    /// </summary>
    /// <param name="id">任务编号。</param>
    /// <param name="artifactId">成果文件编号。</param>
    /// <param name="preview">是否读取预览内容；为 <see langword="false"/> 时只返回校验通过的文件路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>文件路径和可用的预览内容；文件不存在、路径越界或包含符号链接时返回 <see langword="null"/>。</returns>
    internal async Task<TaskArtifactContent?> GetContentAsync(Guid id, string artifactId, bool preview, CancellationToken cancellationToken = default)
    {
        TaskRecord? task = await tasks.GetTaskAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return null;
        }

        IReadOnlyList<TaskEventRecord> history = await events.ListTaskEventsAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
        TaskConversationSnapshot snapshot = TaskConversationSnapshot.Project(history, task.FolderId);
        (ArtifactInfo? artifact, Guid? artifactFolderId) = snapshot.Artifacts.LastOrDefault(item => item.Artifact.Id == artifactId);
        FolderInfo? folder = artifactFolderId is Guid folderId
            ? await folders.GetFolderAsync(folderId, cancellationToken).ConfigureAwait(false)
            : null;
        if (artifact is null || folder is null)
        {
            return null;
        }

        try
        {
            string path = fileGuard.ResolveSafePath(folder.Path, artifact.RelativePath);
            FileInfo file = new(path);
            if (!file.Exists || ContainsSymbolicLink(file, folder.Path))
            {
                return null;
            }

            string extension = file.Extension.ToLowerInvariant();
            if (!preview || file.Length > MaxPreviewBytes || extension is not (".md" or ".markdown" or ".txt" or ".csv"))
            {
                return new(path);
            }

            byte[] buffer = new byte[MaxPreviewBytes + 1];
            await using FileStream stream = File.OpenRead(path);
            int length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            if (length > MaxPreviewBytes)
            {
                return new(path);
            }

            string text = Encoding.UTF8.GetString(buffer, 0, length).TrimStart('\uFEFF');
            return extension == ".csv" ? ParseCsvPreview(path, text, cancellationToken) : new(path, text);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool ContainsSymbolicLink(FileInfo file, string folderPath)
    {
        // 从目标文件逐级向上检查到工作区根目录，拒绝任何符号链接，避免借链接读取目录外文件。
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath));
        for (FileSystemInfo? entry = file; entry is not null && entry.FullName != root;
             entry = entry is FileInfo currentFile ? currentFile.Directory : ((DirectoryInfo)entry).Parent)
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static TaskArtifactContent ParseCsvPreview(string path, string text, CancellationToken cancellationToken)
    {
        using StringReader reader = new(text);
        using Microsoft.VisualBasic.FileIO.TextFieldParser parser = new(reader);
        parser.SetDelimiters(",");
        List<string[]> rows = [];
        try
        {
            while (!parser.EndOfData && rows.Count < MaxCsvPreviewRows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rows.Add(parser.ReadFields() ?? []);
            }
        }
        catch (Microsoft.VisualBasic.FileIO.MalformedLineException)
        {
            // 遇到不规范的 CSV 行时不报错，直接退回纯文本预览。
            return new(path, text);
        }

        return new(path, Rows: rows);
    }
}
