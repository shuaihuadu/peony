// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>可插拔消息通道管理接口（目录、配置 CRUD、密钥同步、测试推送）。</summary>
/// <param name="service">消息通道应用服务。</param>
[ApiController]
[Route("api/channels")]
public sealed class ChannelsController(ChannelService service) : ControllerBase
{
    /// <summary>获取全部已注册消息通道提供方的能力与配置表单元数据。</summary>
    [HttpGet("catalog")]
    public IActionResult ListCatalog() => this.Ok(service.ListCatalog());

    /// <summary>列出全部已配置消息通道及其实时连接状态（绝不回显密钥值）。</summary>
    [HttpGet]
    public async Task<IActionResult> ListAsync(CancellationToken ct) =>
        this.Ok(await service.ListAsync(ct).ConfigureAwait(false));

    /// <summary>新建或保存一条消息通道非敏感配置。</summary>
    [HttpPost]
    public async Task<IActionResult> SaveAsync([FromBody] SaveChannelRequest request, CancellationToken ct)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.ProviderType) || string.IsNullOrWhiteSpace(request.Name))
        {
            return this.ErrorResponse(PeonyErrors.InvalidChannelConfiguration);
        }

        ChannelConfig config = new(
            Id: request.Id ?? string.Empty,
            ProviderType: request.ProviderType,
            Name: request.Name,
            Enabled: request.Enabled,
            EnableBidirectional: request.EnableBidirectional,
            DefaultAgentId: request.DefaultAgentId,
            DefaultFolderId: request.DefaultFolderId,
            ExecutionMode: request.ExecutionMode,
            AllowedUserIds: request.AllowedUserIds ?? [],
            Options: request.Options,
            UpdatedAt: DateTimeOffset.UtcNow);

        OperationResult<ChannelView> result = await service.SaveAsync(config, ct).ConfigureAwait(false);
        return result.Error is not null ? this.ErrorResponse(result.Error) : this.Ok(result.Value);
    }

    /// <summary>同步指定通道的敏感凭据到宿主进程内存并触发长连接热重载（响应仅返回已配置键名）。</summary>
    [HttpPut("{id}/secrets")]
    public async Task<IActionResult> SetSecretsAsync(string id, [FromBody] SetChannelSecretsRequest request, CancellationToken ct)
    {
        if (request?.Secrets is null)
        {
            return this.ErrorResponse(PeonyErrors.InvalidChannelConfiguration);
        }

        IReadOnlyList<string> configuredKeys = await service.SetSecretsAsync(id, request.Secrets, ct).ConfigureAwait(false);
        return this.Ok(new { channelId = id, configuredSecretKeys = configuredKeys });
    }

    /// <summary>向指定消息通道发送一条测试通知。</summary>
    [HttpPost("{id}/test")]
    public async Task<IActionResult> TestAsync(string id, CancellationToken ct)
    {
        ChannelSendResult result = await service.SendTestAsync(id, ct).ConfigureAwait(false);
        return this.Ok(result);
    }

    /// <summary>删除指定消息通道并清理其进程内密钥与长连接。</summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAsync(string id, CancellationToken ct) =>
        await service.DeleteAsync(id, ct).ConfigureAwait(false) ? this.NoContent() : this.NotFound();
}
