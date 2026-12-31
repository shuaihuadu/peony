// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

internal sealed class UsageRecordConfiguration : IEntityTypeConfiguration<UsageRecordEntity>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UsageRecordEntity> builder)
    {
        builder.HasIndex(row => row.RecordedAt);
        builder.HasIndex(row => row.AgentId);
        builder.HasIndex(row => row.ModelId);
    }
}
