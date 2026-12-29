// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 管理一个可实时交互的本机子进程，支持收发消息、后台收集报错信息，并在结束或取消时一并清理衍生子进程。
/// </summary>
public sealed class InteractiveProcessSession : IInteractiveProcessSession
{
    private readonly Process _process;
    private readonly StringBuilder _stderrBuffer;
    private readonly Task _stderrDrainTask;
    private readonly CancellationTokenRegistration _cancelRegistration;
    private bool _disposed;

    /// <summary>
    /// 创建交互式子进程会话，并开始在后台收集错误输出。
    /// </summary>
    /// <param name="process">已经启动的子进程。</param>
    /// <param name="cancellationToken">取消令牌；触发取消时会立即终止子进程树。</param>
    internal InteractiveProcessSession(Process process, CancellationToken cancellationToken = default)
    {
        this._process = process;
        this._stderrBuffer = new StringBuilder();
        this._cancelRegistration = cancellationToken.Register(() => ExternalProcessRunner.TryKillProcessTree(this._process));
        this._stderrDrainTask = Task.Run(
            async () =>
            {
                try
                {
                    string err = await this._process.StandardError.ReadToEndAsync(CancellationToken.None).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(err))
                    {
                        lock (this._stderrBuffer)
                        {
                            this._stderrBuffer.Append(err);
                        }
                    }
                }
                catch (Exception)
                {
                    // Ignore stderr drain failures during process teardown.
                }
            },
            CancellationToken.None);
    }

    /// <summary>
    /// 获取标准输入写入器。
    /// </summary>
    public StreamWriter StandardInput => this._process.StandardInput;

    /// <summary>
    /// 获取标准输出读取器。
    /// </summary>
    public StreamReader StandardOutput => this._process.StandardOutput;

    /// <summary>
    /// 获取子进程是否已经退出。
    /// </summary>
    public bool HasExited => this._process.HasExited;

    /// <summary>
    /// 获取子进程退出码（仅在退出后可读）。
    /// </summary>
    public int ExitCode => this._process.ExitCode;

    /// <summary>
    /// 获取目前已收集的标准错误输出快照。
    /// </summary>
    /// <returns>去首尾空白后的标准错误文本。</returns>
    public string GetStandardErrorSnapshot()
    {
        lock (this._stderrBuffer)
        {
            return this._stderrBuffer.ToString().Trim();
        }
    }

    /// <summary>
    /// 等待子进程退出。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>等待任务。</returns>
    public Task WaitForExitAsync(CancellationToken cancellationToken = default)
    {
        return this._process.WaitForExitAsync(cancellationToken);
    }

    /// <summary>
    /// 主动终止子进程及其派生进程树。
    /// </summary>
    public void KillProcessTree()
    {
        ExternalProcessRunner.TryKillProcessTree(this._process);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (this._disposed)
        {
            return;
        }

        this._disposed = true;
        await this._cancelRegistration.DisposeAsync().ConfigureAwait(false);
        this.KillProcessTree();
        try
        {
            await this._stderrDrainTask.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Ignore teardown errors.
        }

        this._process.Dispose();
    }
}
