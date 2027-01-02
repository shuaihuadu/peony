// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>工作空间全局搜索接口（聊天会话、产物、定时任务）。</summary>
/// <param name="searchService">全局搜索聚合服务。</param>
[ApiController]
[Route("api/search")]
public sealed class SearchController(WorkspaceSearchService searchService) : ControllerBase
{
    /// <summary>按关键词与范围检索聊天会话、产物与定时任务。</summary>
    /// <param name="q">搜索关键词；省略时返回各分类最近条目。</param>
    /// <param name="scope">检索范围：<c>all</c>、<c>tasks</c>、<c>artifacts</c> 或 <c>schedules</c>。</param>
    /// <param name="limit">每类最大返回条数（1–50，默认 8）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按分类聚合的搜索结果。</returns>
    [HttpGet]
    public async Task<IActionResult> SearchAsync(
        [FromQuery] string? q = null,
        [FromQuery] string? scope = "all",
        [FromQuery] int limit = 8,
        CancellationToken cancellationToken = default)
    {
        WorkspaceSearchResponse result = await searchService
            .SearchAsync(q, scope, limit, cancellationToken)
            .ConfigureAwait(false);
        return this.Ok(result);
    }
}
