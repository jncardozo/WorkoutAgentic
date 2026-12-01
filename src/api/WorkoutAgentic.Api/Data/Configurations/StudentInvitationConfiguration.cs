using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkoutAgentic.Api.Features.Auth;

namespace WorkoutAgentic.Api.Data.Configurations;

public sealed class StudentInvitationConfiguration : IEntityTypeConfiguration<StudentInvitation>
{
    public void Configure(EntityTypeBuilder<StudentInvitation> builder)
    {
        builder.HasKey(i => i.TokenHash);
        builder.Property(i => i.TokenHash).HasMaxLength(64);
        builder.Property(i => i.NormalizedEmail).HasMaxLength(180);
        builder.HasIndex(i => i.NormalizedEmail);
    }
}
