// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

/// <summary>基于 EF Core 读写外部聊天会话与本地任务的绑定关系。</summary>
/// <param name="dbContextFactory">创建独立数据库上下文的工厂。</param>
internal sealed class ChannelBindingRepository(IPeonyAIDbContextFactory dbContextFactory) : IChannelBindingRepository
{
    /// <inheritdoc />
    public async Task<ChannelBinding?> FindBindingAsync(
        string channelId,
        string externalChatId,
        string externalThreadId,
        CancellationToken cancellationToken = default)
    {
        string normalizedThread = externalThreadId ?? string.Empty;
        await using PeonyAIDbContext context = dbContextFactory.Build();
        ChannelBindingEntity? entity = await context.ChannelBindings.AsNoTracking()
            .SingleOrDefaultAsync(
                row => row.ChannelId == channelId
                    && row.ExternalChatId == externalChatId
                    && row.ExternalThreadId == normalizedThread,
                cancellationToken)
            .ConfigureAwait(false);
        return entity is null ? null : ToModel(entity);
    }

    /// <inheritdoc />
    public async Task<ChannelBinding> UpsertBindingAsync(ChannelBinding binding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(binding);
        string normalizedThread = binding.ExternalThreadId ?? string.Empty;
        DateTimeOffset now = DateTimeOffset.UtcNow;

        await using PeonyAIDbContext context = dbContextFactory.Build();
        ChannelBindingEntity? existing = await context.ChannelBindings.AsTracking()
            .SingleOrDefaultAsync(
                row => row.ChannelId == binding.ChannelId
                    && row.ExternalChatId == binding.ExternalChatId
                    && row.ExternalThreadId == normalizedThread,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            existing = new ChannelBindingEntity
            {
                Id = binding.Id == Guid.Empty ? Guid.CreateVersion7() : binding.Id,
                ChannelId = binding.ChannelId,
                ExternalChatId = binding.ExternalChatId,
                ExternalThreadId = normalizedThread,
                TaskId = binding.TaskId,
                AgentId = binding.AgentId,
                UpdatedAt = now,
            };
            context.Add(existing);
        }
        else
        {
            existing.TaskId = binding.TaskId;
            existing.AgentId = binding.AgentId;
            existing.UpdatedAt = now;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToModel(existing);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteBindingAsync(
        string channelId,
        string externalChatId,
        string externalThreadId,
        CancellationToken cancellationToken = default)
    {
        string normalizedThread = externalThreadId ?? string.Empty;
        await using PeonyAIDbContext context = dbContextFactory.Build();
        return await context.ChannelBindings
            .Where(row => row.ChannelId == channelId
                && row.ExternalChatId == externalChatId
                && row.ExternalThreadId == normalizedThread)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false) > 0;
    }

    private static ChannelBinding ToModel(ChannelBindingEntity entity) => new(
        entity.Id,
        entity.ChannelId,
        entity.ExternalChatId,
        entity.ExternalThreadId,
        entity.TaskId,
        entity.AgentId,
        entity.UpdatedAt);
}
