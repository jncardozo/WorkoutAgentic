using System.Globalization;
using System.Text;

namespace WorkoutAgentic.Api.Features.PlanillaApi;

internal static partial class PlanillaArchivoFactory
{
    internal static PlanillaArchivo WeeklyPdf(WeeklyReportView report)
    {
        var pages = new List<(WeeklyTrainingView Training, string[] Lines)>();
        var culture = CultureInfo.GetCultureInfo("es-AR");
        foreach (var training in report.Trainings)
        {
            var lines = new List<string>();
            foreach (var exercise in training.Exercises)
            {
                lines.AddRange(WrapNote(exercise.Name));
                lines.AddRange(WrapNote($"Grupo muscular: {exercise.MuscleGroup ?? "Sin especificar"}"));
                foreach (var row in exercise.Rows)
                {
                    var load = row.Unidad switch
                    {
                        "PesoCorporal" => "Al cuerpo",
                        "Tiempo" => row.TiempoSeg is { } seconds ? $"{seconds} s" : "Sin tiempo registrado",
                        _ => row.PesoKg is { } kg ? $"{kg.ToString("0.##", culture)} kg" : "Sin carga registrada",
                    };
                    lines.Add($"Serie {row.NroSerie} | Reps: {row.Reps?.ToString(culture) ?? "Sin registrar"} | {load}"
                        + (row.IsOneRepMax ? " | RM" : "") + (row.Incompleta ? " | Incompleta" : ""));
                    if (!string.IsNullOrWhiteSpace(row.Comments)) lines.AddRange(WrapNote("Comentarios: " + row.Comments));
                    if (!string.IsNullOrWhiteSpace(row.Observations)) lines.AddRange(WrapNote("Observaciones: " + row.Observations));
                }
                lines.Add("");
            }
            foreach (var chunk in lines.Chunk(42)) pages.Add((training, chunk));
            if (lines.Count == 0) pages.Add((training, ["Sin series registradas."]));
        }
        var contents = pages.Select((page, index) =>
        {
            var pdf = new StringBuilder();
            RectanguloPdf(pdf, 0, 765, 595, 77, "0.06 0.08 0.11");
            TextoPdf(pdf, 40, 803, 17, "WORKOUTAGENTIC | REPORTE SEMANAL", "1 0.55 0.25");
            TextoPdf(pdf, 40, 781, 10, $"Del {DateOnly.Parse(report.WeekStart):dd/MM/yyyy} al {DateOnly.Parse(report.WeekEnd):dd/MM/yyyy}", "1 1 1");
            var exercises = report.Trainings.SelectMany(item => item.Exercises).Select(item => WeeklyReports.ExerciseKey(item.Name)).Distinct().Count();
            var series = report.Trainings.Sum(item => item.Exercises.Sum(exercise => exercise.Rows.Count));
            TextoPdf(pdf, 40, 746, 10, $"{report.Trainings.Count} entrenamientos | {exercises} ejercicios | {series} series", "0.2 0.25 0.3");
            var y = 721;
            foreach (var titleLine in WrapNote(page.Training.Name))
            {
                TextoPdf(pdf, 40, y, 11, titleLine, "0.6 0.23 0");
                y -= 14;
            }
            TextoPdf(pdf, 40, y, 9, $"Confirmado: {TimeZoneInfo.ConvertTimeFromUtc(page.Training.ConfirmedUtc, WeeklyReports.TimeZone):dd/MM/yyyy HH:mm}", "0.3 0.35 0.4");
            y = 660;
            foreach (var line in page.Lines)
            {
                TextoPdf(pdf, 40, y, 9, line, "0.12 0.15 0.2");
                y -= 14;
            }
            TextoPdf(pdf, 40, 40, 8, $"Semana completa - entrenamientos confirmados | Página {index + 1} de {pages.Count}", "0.35 0.4 0.45");
            return Ascii(pdf.ToString());
        }).ToArray();
        return new(BuildPdf(contents), $"reporte-semanal-{report.WeekStart}.pdf", TipoPdf);
    }
}
