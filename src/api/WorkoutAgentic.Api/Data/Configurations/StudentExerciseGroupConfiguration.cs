using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkoutAgentic.Api.Data.Entities;

namespace WorkoutAgentic.Api.Data.Configurations;

public sealed class StudentExerciseGroupConfiguration : IEntityTypeConfiguration<StudentExerciseGroup>
{
    public void Configure(EntityTypeBuilder<StudentExerciseGroup> builder)
    {
        builder.ToTable("StudentExerciseGroup");
        builder.HasKey(item => new { item.StudentId, item.ExerciseKey });
        builder.Property(item => item.ExerciseKey).HasMaxLength(500);
        builder.Property(item => item.MuscleGroup).HasMaxLength(120);
        builder.HasOne<Alumno>().WithMany().HasForeignKey(item => item.StudentId).OnDelete(DeleteBehavior.Restrict);
    }
}
