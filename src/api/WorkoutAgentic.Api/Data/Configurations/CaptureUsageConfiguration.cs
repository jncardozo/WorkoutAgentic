using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkoutAgentic.Api.Features.CapturaTexto;

namespace WorkoutAgentic.Api.Data.Configurations;

public sealed class CaptureUsageConfiguration : IEntityTypeConfiguration<CaptureUsage>
{
    public void Configure(EntityTypeBuilder<CaptureUsage> builder)
    {
        builder.ToTable("CaptureUsage");
        builder.HasKey(u => new { u.Scope, u.DayUtc });
        builder.Property(u => u.Scope).HasMaxLength(80);
        builder.HasIndex(u => u.DayUtc);
    }
}
