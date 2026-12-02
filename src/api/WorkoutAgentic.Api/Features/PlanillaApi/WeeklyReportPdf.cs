using System.Globalization;
using System.Text;

namespace WorkoutAgentic.Api.Features.PlanillaApi;

internal static partial class PlanillaArchivoFactory
{
    private const int WeeklyBottom = 70;
    private const int WeeklyLineHeight = 13;
    private const string WeeklyInk = "0.09 0.12 0.17";
    private const string WeeklyMuted = "0.32 0.37 0.43";
    private const string WeeklyOrange = "0.66 0.26 0.02";
    private static readonly int[] WeeklyColumnWidths = [48, 44, 68, 32, 125, 206];
    private static readonly string[] WeeklyColumnNames = ["SERIE", "REPS", "CARGA", "RM", "COMENTARIOS", "OBSERVACIONES"];

    internal static PlanillaArchivo WeeklyPdf(WeeklyReportView report)
    {
        var pages = new List<StringBuilder>();
        var culture = CultureInfo.GetCultureInfo("es-AR");
        foreach (var training in report.Trainings)
        {
            StringBuilder page = null!;
            var y = 0;
            var pageTop = 0;
            void NewPage()
            {
                page = new StringBuilder();
                pages.Add(page);
                y = WeeklyPageHeader(page, report, training, culture);
                pageTop = y;
            }
            NewPage();
            foreach (var exercise in training.Exercises)
            {
                var rows = exercise.Rows.Select(row => WeeklyCells(row, culture)).ToArray();
                var headerHeight = WeeklyExerciseHeight(exercise, false);
                var exerciseHeight = headerHeight + rows.Sum(WeeklyRowHeight);
                // Keep an exercise together whenever it fits on a fresh page.
                if (exerciseHeight <= pageTop - WeeklyBottom && exerciseHeight > y - WeeklyBottom)
                    NewPage();
                if (headerHeight + Math.Min(rows.FirstOrDefault() is { } first ? WeeklyRowHeight(first) : 30, 56) > y - WeeklyBottom)
                    NewPage();
                y = WeeklyExerciseHeader(page, exercise, y, false);
                for (var index = 0; index < rows.Length; index++)
                {
                    var cells = rows[index];
                    var lineCount = cells.Max(cell => cell.Length);
                    var offset = 0;
                    var rowHeight = WeeklyRowHeight(cells);
                    var continuationHeader = WeeklyExerciseHeight(exercise, true);
                    if (rowHeight <= pageTop - WeeklyBottom - continuationHeader && rowHeight > y - WeeklyBottom)
                    {
                        NewPage();
                        y = WeeklyExerciseHeader(page, exercise, y, true);
                    }
                    while (offset < lineCount)
                    {
                        if (y - WeeklyBottom < 42)
                        {
                            NewPage();
                            y = WeeklyExerciseHeader(page, exercise, y, true);
                        }
                        var availableLines = (y - WeeklyBottom - 16) / WeeklyLineHeight;
                        var take = Math.Min(lineCount - offset, availableLines);
                        var fragment = cells.Select((cell, column) => column < 4
                            ? cell : cell.Skip(offset).Take(take).ToArray()).ToArray();
                        if (offset > 0) fragment[0] = [cells[0][0], "(cont.)"];
                        var height = WeeklyRowHeight(fragment);
                        WeeklyRow(page, exercise.Rows[index], fragment, y, height, index);
                        y -= height;
                        offset += take;
                        if (offset < lineCount)
                        {
                            NewPage();
                            y = WeeklyExerciseHeader(page, exercise, y, true);
                        }
                    }
                }
                if (rows.Length == 0)
                {
                    WeeklyText(page, 44, y - 18, 10, "Sin series registradas.", WeeklyMuted);
                    y -= 30;
                }
                y -= 14;
            }
            if (training.Exercises.Count == 0)
                WeeklyText(page, 36, y - 18, 11, "Sin series registradas.", WeeklyMuted);
        }
        for (var index = 0; index < pages.Count; index++)
        {
            var page = pages[index];
            RectanguloPdf(page, 36, 57, 523, 1, "0.81 0.84 0.87");
            WeeklyText(page, 36, 43, 8, "- Sin dato registrado    RM: 1 repetición    * Serie incompleta", WeeklyMuted);
            WeeklyText(page, 36, 27, 8, "WorkoutAgentic | Semana completa | Entrenamientos confirmados", WeeklyMuted);
            WeeklyText(page, 472, 27, 8, $"Página {index + 1} de {pages.Count}", WeeklyMuted);
        }
        return new(BuildPdf(pages.Select(page => Ascii(page.ToString())).ToArray(), useBoldFont: true),
            $"reporte-semanal-{report.WeekStart}.pdf", TipoPdf);
    }

    private static int WeeklyPageHeader(StringBuilder page, WeeklyReportView report, WeeklyTrainingView training, CultureInfo culture)
    {
        RectanguloPdf(page, 0, 758, 595, 84, WeeklyInk);
        WeeklyText(page, 36, 818, 10, "WORKOUTAGENTIC", "1 0.6 0.32", true);
        WeeklyText(page, 36, 790, 23, "Reporte semanal", "1 1 1", true);
        WeeklyText(page, 36, 772, 10, $"Del {DateOnly.Parse(report.WeekStart):dd/MM/yyyy} al {DateOnly.Parse(report.WeekEnd):dd/MM/yyyy}", "0.87 0.9 0.94");
        var exercises = report.Trainings.SelectMany(item => item.Exercises).Select(item => WeeklyReports.ExerciseKey(item.Name)).Distinct().Count();
        var series = report.Trainings.Sum(item => item.Exercises.Sum(exercise => exercise.Rows.Count));
        WeeklyText(page, 36, 739, 10, $"{report.Trainings.Count} entrenamientos   |   {exercises} ejercicios distintos   |   {series} series", WeeklyMuted);
        RectanguloPdf(page, 36, 726, 523, 1, "0.87 0.89 0.92");
        var y = 705;
        foreach (var line in WeeklyWrap(training.Name, 523, 16, true))
        {
            WeeklyText(page, 36, y, 16, line, WeeklyInk, true);
            y -= 19;
        }
        var date = TimeZoneInfo.ConvertTimeFromUtc(training.ConfirmedUtc, WeeklyReports.TimeZone);
        WeeklyText(page, 36, y - 1, 9, $"Confirmado: {date.ToString("dd/MM/yyyy HH:mm", culture)} (Argentina)   |   Entrenamiento #{training.Id}", WeeklyMuted);
        return y - 20;
    }

    private static int WeeklyExerciseHeight(WeeklyExerciseView exercise, bool continuation) =>
        WeeklyWrap(exercise.Name + (continuation ? " (continuación)" : ""), 499, 13, true).Length * 17
        + WeeklyWrap(WeeklyExerciseMeta(exercise), 499, 9).Length * 12 + 34;

    private static string WeeklyExerciseMeta(WeeklyExerciseView exercise) =>
        $"Grupo muscular: {exercise.MuscleGroup ?? "Sin especificar"} | {exercise.Rows.Count} {(exercise.Rows.Count == 1 ? "serie" : "series")}";

    private static int WeeklyExerciseHeader(StringBuilder page, WeeklyExerciseView exercise, int top, bool continuation)
    {
        var titles = WeeklyWrap(exercise.Name + (continuation ? " (continuación)" : ""), 499, 13, true);
        var groups = WeeklyWrap(WeeklyExerciseMeta(exercise), 499, 9);
        var height = titles.Length * 17 + groups.Length * 12 + 10;
        RectanguloPdf(page, 36, top - height, 523, height, "0.97 0.95 0.92");
        RectanguloPdf(page, 36, top - height, 3, height, "1 0.42 0.05");
        var y = top - 18;
        foreach (var line in titles) { WeeklyText(page, 48, y, 13, line, WeeklyInk, true); y -= 17; }
        foreach (var line in groups) { WeeklyText(page, 48, y, 9, line, WeeklyMuted); y -= 12; }
        var tableTop = top - height;
        RectanguloPdf(page, 36, tableTop - 24, 523, 24, "0.9 0.92 0.94");
        var x = 36;
        for (var column = 0; column < WeeklyColumnNames.Length; column++)
        {
            WeeklyText(page, x + 8, tableTop - 15, 8, WeeklyColumnNames[column], WeeklyInk, true);
            x += WeeklyColumnWidths[column];
        }
        return tableTop - 24;
    }

    private static string[][] WeeklyCells(FilaConfirmadaVista row, CultureInfo culture)
    {
        var load = row.Unidad switch
        {
            "PesoCorporal" => "Al cuerpo",
            "Tiempo" => row.TiempoSeg is { } seconds ? $"{seconds} s" : "Sin tiempo",
            _ => row.PesoKg is { } kg ? $"{kg.ToString("0.##", culture)} kg" : "Sin carga",
        };
        string[] values = [row.NroSerie.ToString(culture) + (row.Incompleta ? " *" : ""),
            row.Reps?.ToString(culture) ?? "-", load, row.IsOneRepMax ? "RM" : "-",
            string.IsNullOrWhiteSpace(row.Comments) ? "-" : row.Comments,
            string.IsNullOrWhiteSpace(row.Observations) ? "-" : row.Observations];
        return values.Select((value, column) => WeeklyWrap(value, WeeklyColumnWidths[column] - 16, 10)).ToArray();
    }

    private static int WeeklyRowHeight(string[][] cells) => Math.Max(30, cells.Max(cell => cell.Length) * WeeklyLineHeight + 16);

    private static void WeeklyRow(StringBuilder page, FilaConfirmadaVista row, string[][] cells, int top, int height, int index)
    {
        RectanguloPdf(page, 36, top - height, 523, height, index % 2 == 0 ? "0.97 0.98 0.99" : "1 1 1");
        var x = 36;
        for (var column = 0; column < cells.Length; column++)
        {
            if (column > 0) RectanguloPdf(page, x, top - height, 0.5, height, "0.88 0.9 0.92");
            for (var line = 0; line < cells[column].Length; line++)
                WeeklyText(page, x + 8, top - 18 - line * WeeklyLineHeight, 10, cells[column][line],
                    column == 0 && row.Incompleta ? WeeklyOrange : WeeklyInk, column < 2);
            x += WeeklyColumnWidths[column];
        }
        RectanguloPdf(page, 36, top - height, 523, 0.5, "0.82 0.85 0.88");
    }

    private static void WeeklyText(StringBuilder pdf, double x, double y, int size, string text, string color, bool bold = false) =>
        pdf.Append(color).Append(" rg BT /").Append(bold ? "F2 " : "F1 ").Append(size).Append(" Tf ")
            .Append(x.ToString("0.##", CultureInfo.InvariantCulture)).Append(' ')
            .Append(y.ToString("0.##", CultureInfo.InvariantCulture)).Append(" Td <")
            .Append(Convert.ToHexString(Encoding.Latin1.GetBytes(text))).AppendLine("> Tj ET");
}
