// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 读写对话任务记录的数据存储接口。
/// </summary>
public interface ITaskRepository
{
    /// <summary>
    /// 读取全部对话任务记录。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>任务列表。</returns>
    Task<IReadOnlyList<TaskRecord>> ListTasksAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 按页读取对话任务；置顶的对话排在最前，其余按最近更新时间倒序排列。
    /// </summary>
    /// <param name="pageNumber">当前页码，从 1 开始。</param>
    /// <param name="pageSize">每页最多显示的条数。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含当前页数据和总数的分页结果。</returns>
    Task<PagedResult<TaskRecord>> ListTaskPageAsync(int pageNumber, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// 按可选关键词、智能体标识和工作目录筛选并分页读取对话任务。
    /// </summary>
    /// <param name="pageNumber">当前页码，从 1 开始。</param>
    /// <param name="pageSize">每页最多显示的条数。</param>
    /// <param name="query">可选的标题关键词（不区分大小写）。</param>
    /// <param name="agentId">可选的智能体标识筛选。</param>
    /// <param name="folderId">可选的工作目录标识筛选。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含当前页数据和总数的分页结果。</returns>
    Task<PagedResult<TaskRecord>> ListTaskPageAsync(
        int pageNumber,
        int pageSize,
        string? query,
        string? agentId = null,
        Guid? folderId = null,
        CancellationToken cancellationToken = default) =>
        this.ListTaskPageAsync(pageNumber, pageSize, cancellationToken);

    /// <summary>
    /// 按编号查询单条对话任务记录。
    /// </summary>
    /// <param name="taskId">任务编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>找到的任务记录；不存在时返回 <see langword="null"/>。</returns>
    Task<TaskRecord?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 将对话移到置顶队列最前，或取消置顶。
    /// </summary>
    /// <param name="taskId">任务编号。</param>
    /// <param name="pinned">为 <see langword="true"/> 时置顶，为 <see langword="false"/> 时取消置顶。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>找到并更新成功返回 <see langword="true"/>，任务不存在时返回 <see langword="false"/>。</returns>
    Task<bool> SetTaskPinnedAsync(Guid taskId, bool pinned, CancellationToken cancellationToken = default);

    /// <summary>
    /// 修改对话标题，不刷新它的最后活动时间。
    /// </summary>
    /// <param name="taskId">任务编号。</param>
    /// <param name="title">新的对话标题。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>找到并更新成功返回 <see langword="true"/>，任务不存在时返回 <see langword="false"/>。</returns>
    Task<bool> RenameTaskAsync(Guid taskId, string title, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除对话主记录以及数据库中关联的事件、审批和文件改动记录。
    /// </summary>
    /// <param name="taskId">任务编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>找到并删除成功返回 <see langword="true"/>，任务不存在时返回 <see langword="false"/>。</returns>
    Task<bool> DeleteTaskAsync(Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 创建并保存一条新的对话任务记录。
    /// </summary>
    /// <param name="folderId">绑定的工作文件夹编号；不绑定文件夹时为 <see langword="null"/>。</param>
    /// <param name="title">对话标题。</param>
    /// <param name="agentId">执行本次对话的智能体编号。</param>
    /// <param name="executionMode">协作模式（如仅分析建议、修改前询问、直接代办）。</param>
    /// <param name="status">任务初始状态。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>创建并保存后的任务记录。</returns>
    Task<TaskRecord> CreateTaskAsync(Guid? folderId, string title, string agentId, AgentExecutionMode executionMode, string status, CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新任务的运行状态，并按需记录外部智能体返回的原生会话编号。
    /// </summary>
    /// <param name="taskId">任务编号。</param>
    /// <param name="status">新的运行状态。</param>
    /// <param name="externalSessionId">外部智能体的原生会话编号；不需要更新时传 <see langword="null"/>。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存任务。</returns>
    Task UpdateTaskStateAsync(Guid taskId, string status, string? externalSessionId = null, CancellationToken cancellationToken = default);
}
