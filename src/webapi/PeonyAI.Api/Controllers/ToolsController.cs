// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>内置工具管理接口。</summary>
/// <param name="registry">工具管理服务。</param>
[ApiController]
[Route("api/tools")]
public sealed class ToolsController(BuiltInToolRegistry registry) : ControllerBase
{
    /// <summary>列出内置工具。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>工具列表。</returns>
    [HttpGet]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        this.Ok(await registry.ListToolsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>设置工具开关。</summary>
    /// <param name="id">工具标识。</param>
    /// <param name="request">开关请求。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>更新后的工具。</returns>
    [HttpPatch("{id}")]
    public async Task<IActionResult> SetEnabledAsync(string id, [FromBody] ToggleEnabledRequest request, CancellationToken cancellationToken)
    {
        BuiltInToolDescriptor? updated = await registry.SetEnabledAsync(id, request.Enabled, cancellationToken).ConfigureAwait(false);
        return updated is null ? this.NotFound() : this.Ok(updated);
    }
}
