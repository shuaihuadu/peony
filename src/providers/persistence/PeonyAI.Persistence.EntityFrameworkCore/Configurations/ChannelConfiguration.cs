// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

internal sealed class ChannelConfiguration : IEntityTypeConfiguration<ChannelEntity>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ChannelEntity> builder)
    {
        builder.HasIndex(row => row.ProviderType);
    }
}
