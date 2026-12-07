using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.Routines;

namespace WorkoutAgentic.Api.Data.Configurations;

public sealed class ImportedRoutineConfiguration : IEntityTypeConfiguration<ImportedRoutine>
{
    public void Configure(EntityTypeBuilder<ImportedRoutine> builder)
    {
        builder.HasKey(r => r.Id);
        builder.HasOne<Alumno>().WithMany().HasForeignKey(r => r.StudentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => new { r.StudentId, r.Confirmed });
        builder.Property(r => r.Name).HasMaxLength(120);
        builder.Property(r => r.FileName).HasMaxLength(200);
    }
}

public sealed class RoutineNoteConfiguration : IEntityTypeConfiguration<RoutineNote>
{
    public void Configure(EntityTypeBuilder<RoutineNote> builder)
    {
        builder.HasKey(n => n.Id);
        builder.HasOne(n => n.Routine).WithMany().HasForeignKey(n => n.RoutineId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(n => new { n.RoutineId, n.ExerciseId, n.WeekStart }).IsUnique();
        builder.Property(n => n.ExerciseId).HasMaxLength(100);
        builder.Property(n => n.WeekStart).HasMaxLength(10);
        builder.Property(n => n.Revision).IsConcurrencyToken();
        builder.Property(n => n.Text).HasMaxLength(12000);
    }
}
