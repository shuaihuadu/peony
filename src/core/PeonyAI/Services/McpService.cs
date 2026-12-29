// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PeonyAI;

/// <summary>
/// 管理 MCP 服务配置并测试连接。
/// </summary>
/// <param name="store">MCP 服务仓储。</param>
/// <param name="manager">MCP 客户端管理器。</param>
/// <param name="logger">记录配置变更。</param>
public sealed class McpService(IMcpServerRepository store, McpClientManager manager, ILogger<McpService> logger)
{
    /// <summary>
    /// 创建不输出运行日志的 MCP 配置服务。
    /// </summary>
    /// <param name="store">MCP 服务仓储。</param>
    /// <param name="manager">MCP 客户端管理器。</param>
    public McpService(IMcpServerRepository store, McpClientManager manager)
        : this(store, manager, NullLogger<McpService>.Instance)
    {
    }

    /// <inheritdoc cref="IMcpServerRepository.ListMcpServersAsync" />
    public Task<IReadOnlyList<McpServerDefinition>> ListAsync(CancellationToken cancellationToken = default) =>
        store.ListMcpServersAsync(cancellationToken);

    /// <summary>
    /// 保存 MCP 服务配置，保存时不会主动发起连接测试。
    /// </summary>
    /// <param name="server">服务配置；未填写编号时会自动生成新编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的服务配置。</returns>
    public Task<McpServerDefinition> SaveAsync(McpServerDefinition server, CancellationToken cancellationToken = default)
    {
        McpServerDefinition normalized = string.IsNullOrWhiteSpace(server.Id)
            ? server with { Id = $"mcp-{Guid.CreateVersion7():N}", CreatedAt = DateTimeOffset.UtcNow }
            : server;
        return this.SaveConfigurationAsync(normalized, cancellationToken);
    }

    /// <inheritdoc cref="IMcpServerRepository.DeleteMcpServerAsync" />
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        bool deleted = await store.DeleteMcpServerAsync(id, cancellationToken).ConfigureAwait(false);
        if (deleted)
        {
            logger.LogInformation("MCP server {ServerId} configuration was deleted.", id);
        }

        return deleted;
    }

    /// <summary>
    /// 测试指定 MCP 服务能否连通，并返回它提供的工具名称列表。
    /// </summary>
    /// <param name="id">服务编号。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>测试结果；找不到对应服务配置时返回 <see langword="null"/>。</returns>
    public async Task<McpTestResult?> TestAsync(string id, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<McpServerDefinition> servers = await store.ListMcpServersAsync(cancellationToken).ConfigureAwait(false);
        McpServerDefinition? server = servers.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        return server is null ? null : await manager.TestServerAsync(server, cancellationToken).ConfigureAwait(false);
    }

    private async Task<McpServerDefinition> SaveConfigurationAsync(McpServerDefinition server, CancellationToken cancellationToken = default)
    {
        McpServerDefinition saved = await store.UpsertMcpServerAsync(server, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("MCP server {ServerId} configuration was saved; enabled: {Enabled}.", saved.Id, saved.Enabled);
        return saved;
    }
}
