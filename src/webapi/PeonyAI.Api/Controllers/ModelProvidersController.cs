// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>模型 Provider 管理接口。</summary>
/// <param name="service">模型配置服务。</param>
[ApiController]
[Route("api/models/providers")]
public sealed class ModelProvidersController(ModelProviderService service) : ControllerBase
{
    /// <summary>
    /// 获取内置模型厂商快捷预设与各平台端点的字段能力目录。
    /// </summary>
    /// <returns>模型厂商预设与端点元数据目录。</returns>
    [HttpGet("catalog")]
    public IActionResult GetCatalog() => this.Ok(service.GetCatalog());

    /// <summary>
    /// 列出已保存的全部模型提供方配置。
    /// </summary>
    /// <param name="ct">取消令牌。</param>
    /// <returns>模型配置列表。</returns>
    [HttpGet]
    public async Task<IActionResult> ListAsync(CancellationToken ct) => this.Ok(await service.ListAsync(ct).ConfigureAwait(false));

    /// <summary>创建模型 Provider。</summary>
    /// <param name="config">模型配置。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>保存后的配置。</returns>
    [HttpPost]
    public async Task<IActionResult> CreateAsync([FromBody] ModelProviderConfig config, CancellationToken ct)
    {
        try
        {
            return this.Ok(await service.CreateAsync(config, ct).ConfigureAwait(false));
        }
        catch (OperationValidationException exception)
        {
            return this.ErrorResponse(exception.Error);
        }
    }

    /// <summary>更新模型 Provider。</summary>
    /// <param name="id">Provider 标识。</param>
    /// <param name="config">模型配置。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>保存后的配置。</returns>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateAsync(string id, [FromBody] ModelProviderConfig config, CancellationToken ct)
    {
        try
        {
            return this.Ok(await service.UpdateAsync(id, config, ct).ConfigureAwait(false));
        }
        catch (OperationValidationException exception)
        {
            return this.ErrorResponse(exception.Error);
        }
    }

    /// <summary>删除模型 Provider。</summary>
    /// <param name="id">Provider 标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>删除结果。</returns>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAsync(string id, CancellationToken ct) =>
        await service.DeleteAsync(id, ct).ConfigureAwait(false) ? this.NoContent() : this.NotFound();

    /// <summary>
    /// 设置或清除指定模型提供方的内存密钥（支持单密钥或命名多键凭据包）。
    /// </summary>
    /// <param name="id">模型提供方编号。</param>
    /// <param name="request">凭据请求。</param>
    /// <returns>凭据是否已生效的状态。</returns>
    [HttpPut("{id}/secret")]
    public IActionResult SetSecret(string id, [FromBody] SetModelSecretRequest request) =>
        this.Ok(new
        {
            providerId = id,
            hasSecret = request.Secrets is not null
                ? service.SetSecrets(id, request.Secrets)
                : service.SetSecret(id, request.Secret),
        });

    /// <summary>测试模型连接。</summary>
    /// <param name="id">Provider 标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>测试结果。</returns>
    [HttpPost("{id}/test")]
    public async Task<IActionResult> TestAsync(string id, CancellationToken ct)
    {
        ModelConnectionTestResult? result = await service.TestAsync(id, ct).ConfigureAwait(false);
        return result is null ? this.NotFound() : this.Ok(result);
    }
}
