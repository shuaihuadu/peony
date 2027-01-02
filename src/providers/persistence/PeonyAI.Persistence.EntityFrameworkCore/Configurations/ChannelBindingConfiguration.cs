// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

internal sealed class ChannelBindingConfiguration : IEntityTypeConfiguration<ChannelBindingEntity>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ChannelBindingEntity> builder)
    {
        builder.HasIndex(row => new { row.ChannelId, row.ExternalChatId, row.ExternalThreadId }).IsUnique();
        builder.HasOne<ChannelEntity>()
            .WithMany()
            .HasForeignKey(row => row.ChannelId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
