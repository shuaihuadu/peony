// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

/// <summary>基于 EF Core 读写消息通道非敏感配置。</summary>
/// <param name="dbContextFactory">创建独立数据库上下文的工厂。</param>
internal sealed class ChannelRepository(IPeonyAIDbContextFactory dbContextFactory) : IChannelRepository
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ChannelConfig>> ListChannelsAsync(CancellationToken cancellationToken = default)
    {
        await using PeonyAIDbContext context = dbContextFactory.Build();
        List<ChannelEntity> entities = await context.Channels.AsNoTracking()
            .OrderByDescending(row => row.UpdatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return entities.Select(ToModel).ToArray();
    }

    /// <inheritdoc />
    public async Task<ChannelConfig?> GetChannelAsync(string id, CancellationToken cancellationToken = default)
    {
        await using PeonyAIDbContext context = dbContextFactory.Build();
        ChannelEntity? entity = await context.Channels.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            .ConfigureAwait(false);
        return entity is null ? null : ToModel(entity);
    }

    /// <inheritdoc />
    public async Task<ChannelConfig> UpsertChannelAsync(ChannelConfig channel, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        ChannelEntity entity = new()
        {
            Id = channel.Id,
            ProviderType = channel.ProviderType.Trim().ToLowerInvariant(),
            Name = channel.Name.Trim(),
            Enabled = channel.Enabled,
            EnableBidirectional = channel.EnableBidirectional,
            DefaultAgentId = string.IsNullOrWhiteSpace(channel.DefaultAgentId) ? null : channel.DefaultAgentId.Trim(),
            DefaultFolderId = channel.DefaultFolderId,
            ExecutionMode = channel.ExecutionMode,
            AllowedUserIdsJson = JsonSerializer.Serialize(
                channel.AllowedUserIds.Where(static u => !string.IsNullOrWhiteSpace(u)).Select(static u => u.Trim()).Distinct(StringComparer.Ordinal).ToArray(),
                JsonDefaults.Web),
            OptionsJson = channel.Options is { Count: > 0 }
                ? JsonSerializer.Serialize(channel.Options, JsonDefaults.Web)
                : null,
            UpdatedAt = now,
        };

        await using PeonyAIDbContext context = dbContextFactory.Build();
        ChannelEntity? existing = await context.Channels.AsTracking()
            .SingleOrDefaultAsync(row => row.Id == entity.Id, cancellationToken)
            .ConfigureAwait(false);
        if (existing is null)
        {
            context.Add(entity);
        }
        else
        {
            context.Entry(existing).CurrentValues.SetValues(entity);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToModel(entity);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteChannelAsync(string id, CancellationToken cancellationToken = default)
    {
        await using PeonyAIDbContext context = dbContextFactory.Build();
        return await context.Channels.Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) > 0;
    }

    private static ChannelConfig ToModel(ChannelEntity entity)
    {
        string[] allowedUsers = string.IsNullOrWhiteSpace(entity.AllowedUserIdsJson)
            ? []
            : JsonSerializer.Deserialize<string[]>(entity.AllowedUserIdsJson, JsonDefaults.Web) ?? [];
        Dictionary<string, string>? options = string.IsNullOrWhiteSpace(entity.OptionsJson)
            ? null
            : JsonSerializer.Deserialize<Dictionary<string, string>>(entity.OptionsJson, JsonDefaults.Web);
        return new ChannelConfig(
            entity.Id,
            entity.ProviderType,
            entity.Name,
            entity.Enabled,
            entity.EnableBidirectional,
            entity.DefaultAgentId,
            entity.DefaultFolderId,
            entity.ExecutionMode,
            allowedUsers,
            options,
            entity.UpdatedAt);
    }
}
