// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PeonyAI;

/// <summary>
/// 管理模型提供方的配置和凭据，并测试模型连接。
/// </summary>
/// <param name="store">模型提供方仓储。</param>
/// <param name="secrets">凭据存储。</param>
/// <param name="factory">模型客户端工厂。</param>
/// <param name="logger">记录配置操作和连接故障的运行日志。</param>
public sealed class ModelProviderService(
    IModelProviderRepository store,
    IModelSecretStore secrets,
    ChatClientFactory factory,
    ILogger<ModelProviderService> logger)
{
    /// <summary>
    /// 创建不记录运行日志的模型提供方服务。
    /// </summary>
    /// <param name="store">模型提供方仓储。</param>
    /// <param name="secrets">凭据存储。</param>
    /// <param name="factory">模型客户端工厂。</param>
    public ModelProviderService(IModelProviderRepository store, IModelSecretStore secrets, ChatClientFactory factory)
        : this(store, secrets, factory, NullLogger<ModelProviderService>.Instance)
    {
    }

    /// <summary>
    /// 获取模型配置页使用的厂商快捷预设与平台端点元数据目录。
    /// </summary>
    /// <returns>包含预设与各平台支持组合的目录。</returns>
    public ModelProviderCatalog GetCatalog() => ModelProviderCatalogProvider.GetCatalog();

    /// <inheritdoc cref="IModelProviderRepository.ListModelProvidersAsync" />
    public Task<IReadOnlyList<ModelProviderConfig>> ListAsync(CancellationToken cancellationToken = default) =>
        store.ListModelProvidersAsync(cancellationToken);

    /// <summary>
    /// 保存模型提供方配置。
    /// </summary>
    /// <param name="config">模型配置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的配置。</returns>
    /// <remarks>未填写编号时会自动生成新编号；填写了已有编号时会更新对应的配置。</remarks>
    public Task<ModelProviderConfig> CreateAsync(ModelProviderConfig config, CancellationToken cancellationToken = default)
    {
        ValidateForSave(config);
        ModelProviderConfig normalized = string.IsNullOrWhiteSpace(config.Id)
            ? config with { Id = $"provider-{Guid.CreateVersion7():N}" }
            : config;
        return this.LogCreationAsync(store.UpsertModelProviderAsync(normalized, cancellationToken));
    }

    private async Task<ModelProviderConfig> LogCreationAsync(Task<ModelProviderConfig> save)
    {
        ModelProviderConfig saved = await save.ConfigureAwait(false);
        logger.LogInformation("Model provider {ProviderId} configuration was saved.", saved.Id);
        return saved;
    }

    /// <summary>
    /// 更新指定的模型提供方配置。
    /// </summary>
    /// <param name="id">模型提供方编号。</param>
    /// <param name="config">新的模型配置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的配置。</returns>
    /// <remarks>
    /// 保存后会清理旧的连接缓存，让新配置立即生效。如果认证方式、租户、客户端或订阅发生变更，也会一并清除旧的临时密钥，避免用错凭据。
    /// </remarks>
    public async Task<ModelProviderConfig> UpdateAsync(string id, ModelProviderConfig config, CancellationToken cancellationToken = default)
    {
        ValidateForSave(config);
        IReadOnlyList<ModelProviderConfig> providers = await store.ListModelProvidersAsync(cancellationToken).ConfigureAwait(false);
        ModelProviderConfig? previous = providers.FirstOrDefault(provider => string.Equals(provider.Id, id, StringComparison.OrdinalIgnoreCase));
        ModelProviderConfig saved = await store.UpsertModelProviderAsync(config with { Id = id }, cancellationToken).ConfigureAwait(false);
        // 认证参数变更后清除内存中的旧密钥，防止继续复用原账号或原认证方式的凭据。
        bool resetCredentials = previous is not null && (previous.AuthenticationMethod != config.AuthenticationMethod
            || previous.TenantId != config.TenantId || previous.ClientId != config.ClientId || previous.SubscriptionId != config.SubscriptionId);
        if (resetCredentials)
        {
            secrets.SetSecret(id, null);
        }

        factory.InvalidateProvider(id);
        logger.LogInformation("Model provider {ProviderId} configuration was updated; runtime credential reset: {CredentialReset}.", id, resetCredentials);
        return saved;
    }

    private static void ValidateForSave(ModelProviderConfig config)
    {
        if (ChatClientFactory.GetConfigurationError(config) is { } failure)
        {
            throw new OperationValidationException(failure.Error, failure.Message, nameof(config));
        }
    }

    /// <summary>
    /// 删除模型提供方，并在成功后清除它的内存密钥和连接缓存。
    /// </summary>
    /// <param name="id">模型提供方编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>删除成功返回 <see langword="true"/>；找不到该配置时返回 <see langword="false"/>。</returns>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!await store.DeleteModelProviderAsync(id, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        secrets.SetSecret(id, null);
        factory.InvalidateProvider(id);
        logger.LogInformation("Model provider {ProviderId} was deleted.", id);
        return true;
    }

    /// <summary>
    /// 更新模型提供方的内存密钥，并清理旧的连接缓存。
    /// </summary>
    /// <param name="id">模型提供方编号。</param>
    /// <param name="secret">API Key 或客户端密钥；为空或仅含空白时会清除当前密钥。</param>
    /// <returns>操作完成后该提供方是否已有可用密钥。</returns>
    public bool SetSecret(string id, string? secret)
    {
        secrets.SetSecret(id, secret);
        factory.InvalidateProvider(id);
        bool hasSecret = secrets.HasSecret(id);
        logger.LogInformation("Model provider {ProviderId} runtime credential was {Action}.", id, hasSecret ? "updated" : "cleared");
        return hasSecret;
    }

    /// <summary>
    /// 更新模型提供方的多键内存凭据包，并清理旧的连接缓存。
    /// </summary>
    /// <param name="id">模型提供方编号。</param>
    /// <param name="secretValues">命名密钥键值对；为空时清除当前凭据。</param>
    /// <returns>操作完成后该提供方是否已有可用凭据。</returns>
    public bool SetSecrets(string id, IReadOnlyDictionary<string, string>? secretValues)
    {
        secrets.SetSecrets(id, secretValues);
        factory.InvalidateProvider(id);
        bool hasSecret = secrets.HasSecret(id);
        logger.LogInformation("Model provider {ProviderId} runtime credential bundle was {Action}.", id, hasSecret ? "updated" : "cleared");
        return hasSecret;
    }

    /// <summary>
    /// 向模型发送一条简短消息，测试配置和凭据是否能正常连通。
    /// </summary>
    /// <param name="id">模型提供方编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>测试结果；找不到该配置时返回 <see langword="null"/>。</returns>
    public async Task<ModelConnectionTestResult?> TestAsync(string id, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ModelProviderConfig> providers = await store.ListModelProvidersAsync(cancellationToken).ConfigureAwait(false);
        ModelProviderConfig? config = providers.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        if (config is null)
        {
            return null;
        }

        try
        {
            using IChatClient client = factory.CreateClient(config);
            ChatResponse response = await client.GetResponseAsync(
                [new ChatMessage(ChatRole.User, "Reply with OK.")],
                new ChatOptions { MaxOutputTokens = 16 }, cancellationToken).ConfigureAwait(false);
            return new ModelConnectionTestResult(true, response.Text ?? "OK");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Model provider {ProviderId} connection test failed: {ErrorType}.", id, ex.GetType().Name);
            (string errorCode, string message) = ex switch
            {
                CredentialUnavailableException when config.AuthenticationMethod == ModelAuthenticationMethod.DefaultAzureCredential =>
                    ("model.connection_default_azure_credential_unavailable", "No default Azure credential is available. Configure an Azure identity for the host or choose another authentication method."),
                CredentialUnavailableException when config.AuthenticationMethod == ModelAuthenticationMethod.AzureCli =>
                    ("model.connection_cli_unavailable", "Azure CLI credentials are unavailable. Sign in with az login."),
                AuthenticationFailedException => ("model.connection_identity_failed", "Authentication failed. Check the configured identity and permissions."),
                ClientResultException { Status: 401 } => ("model.connection_unauthorized", "Authentication was rejected. Check the configured credentials."),
                ClientResultException { Status: 403 } => ("model.connection_forbidden", "Access was denied. Check permissions and network restrictions."),
                ClientResultException { Status: 404 } => ("model.connection_not_found", "Endpoint or model deployment was not found."),
                InvalidOperationException => ("model.connection_settings_missing", "A required model setting or credential is missing."),
                _ => ("model.connection_failed", "Model connection failed. Check the endpoint, model and authentication settings."),
            };
            return new ModelConnectionTestResult(false, message) { ErrorCode = errorCode };
        }
    }
}
