namespace WorkoutAgentic.Api.Data.Entities;

// Etiqueta explícita del alumno; no modifica los snapshots de series confirmadas.
public sealed class StudentExerciseGroup
{
    public int StudentId { get; set; }
    public string ExerciseKey { get; set; } = string.Empty;
    public string? MuscleGroup { get; set; }
}
