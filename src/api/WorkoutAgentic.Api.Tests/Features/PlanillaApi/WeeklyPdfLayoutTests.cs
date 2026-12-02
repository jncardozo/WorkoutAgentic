using System.Text;
using System.Text.RegularExpressions;
using WorkoutAgentic.Api.Features.PlanillaApi;

namespace WorkoutAgentic.Api.Tests.Features.PlanillaApi;

public sealed class WeeklyPdfLayoutTests
{
    [Fact]
    public void WeeklyPdf_ExercisesThatFitOnOnePage_KeepEverySeriesWithTheirHeading()
    {
        var exercises = Enumerable.Range(1, 7).Select(index => new WeeklyExerciseView($"Ejercicio {index}", "Piernas",
            Enumerable.Range(1, 4).Select(series => Row(series, observations: $"NOTA_{index}_{series}")).ToList())).ToList();

        var pages = Pages(PlanillaArchivoFactory.WeeklyPdf(Report(exercises)));

        Assert.True(pages.Length > 1);
        foreach (var exercise in exercises)
        {
            var page = Assert.Single(pages, page => page.Contains(exercise.Name));
            foreach (var row in exercise.Rows) Assert.Contains(row.Observations!, page);
        }
        Assert.All(pages, page =>
        {
            Assert.Contains("Entrenamiento de prueba", page);
            Assert.Contains("COMENTARIOS", page);
            Assert.Contains("OBSERVACIONES", page);
            Assert.Contains("Página", page);
        });
    }

    [Fact]
    public void WeeklyPdf_NoteLongerThanOnePage_RepeatsExerciseColumnsAndSeriesContextWithoutDroppingWords()
    {
        var words = Enumerable.Range(1, 600).Select(number => $"dato{number:D4}").ToArray();
        var report = Report([new("Press de banca", null, [Row(3, comments: "efectiva", observations: string.Join(' ', words))])]);

        var pages = Pages(PlanillaArchivoFactory.WeeklyPdf(report));

        Assert.True(pages.Length > 1);
        Assert.All(pages, page =>
        {
            Assert.Contains("Press de banca", page);
            Assert.Contains("OBSERVACIONES", page);
            Assert.Contains("REPS", page);
            Assert.Contains("40 kg", page);
        });
        Assert.Contains("continuación", pages[1]);
        Assert.Contains("(cont.)", pages[1]);
        var text = string.Join(' ', pages);
        foreach (var word in words) Assert.Single(Regex.Matches(text, word));
    }

    [Fact]
    public void WeeklyPdf_LongUnbrokenNotesAndHeadings_StayWithinPrintableBounds()
    {
        var report = Report([new(new string('W', 130), new string('M', 120),
            [Row(1, observations: new string('W', 1000) + " FIN_NOTA")])]);

        var file = PlanillaArchivoFactory.WeeklyPdf(report);
        var pdf = Encoding.ASCII.GetString(file.Contenido);

        Assert.Contains("FIN_NOTA", string.Join(' ', Pages(file)));
        foreach (Match match in Regex.Matches(pdf, @"([\d.]+) ([\d.]+) Td <([0-9A-F]*)> Tj"))
        {
            var x = double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            var y = double.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(x, 36, 551);
            Assert.InRange(y, 27, 818);
        }
    }

    [Fact]
    public void WeeklyPdf_DeclaredRmMissingValuesAndBodyweight_AreDistinctFromNotes()
    {
        var report = Report([new("Press de banca", null, [Row(1) with { Reps = 1, IsOneRepMax = true },
            Row(2) with { Reps = null, PesoKg = null, Incompleta = true },
            Row(3) with { PesoKg = null, Unidad = "PesoCorporal" }])]);

        var text = string.Join(' ', Pages(PlanillaArchivoFactory.WeeklyPdf(report)));

        Assert.Contains("Sin carga", text);
        Assert.Contains("Al cuerpo", text);
        Assert.Contains("2 *", text);
        Assert.Contains("Sin especificar", text);
        Assert.Contains("RM: 1 repetición", text);
    }

    [Fact]
    public void WeeklyPdf_RepresentativeWeek_ExportsReviewFixtureWithoutMutatingSource()
    {
        var names = new[] { "Sillón de cuádriceps", "Camilla de isquiotibiales", "Aductores en máquina", "Press de banca", "Remo con mancuerna", "Press inclinado con mancuernas" };
        var trainings = Enumerable.Range(0, 2).Select(day => new WeeklyTrainingView(day + 1,
            day == 0 ? "Entrenamiento de piernas" : "Pecho y espalda",
            new DateTime(2026, 11, 24 + day * 2, 23, 20, 0, DateTimeKind.Utc),
            names.Skip(day * 3).Take(3).Select((name, index) => new WeeklyExerciseView(name, day == 0 ? "Piernas" : null,
                Enumerable.Range(1, 4).Select(series => Row(series,
                    comments: series <= 2 ? "aproximación" : "efectiva",
                    observations: series == 3 ? day == 0
                        ? "Noté tensión en la pierna derecha. Completé la serie con control."
                        : "Sentí un leve tirón en el hombro derecho. Bajé el peso y completé la serie con control." : null)
                    with { EjercicioCanonical = name, Reps = 12 - (series - 1) * 2, PesoKg = 20 + index * 10 + series * 5 }).ToList())).ToList())).ToList();
        var report = new WeeklyReportView("2026-11-23", "2026-11-29", trainings);
        var before = System.Text.Json.JsonSerializer.Serialize(report);

        var file = PlanillaArchivoFactory.WeeklyPdf(report);

        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(report));
        Assert.Equal("application/pdf", file.TipoContenido);
        if (Environment.GetEnvironmentVariable("WA_EXPORT_REVIEW_DIR") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, "weekly-report-example.pdf"), file.Contenido);
        }
    }

    private static FilaConfirmadaVista Row(int number, string? comments = null, string? observations = null) =>
        new(number, "Ejercicio", number, 12, 40, "Kg", null, false, comments, observations);

    private static WeeklyReportView Report(List<WeeklyExerciseView> exercises) =>
        new("2026-11-23", "2026-11-29", [new(1, "Entrenamiento de prueba", new DateTime(2026, 11, 26, 15, 0, 0, DateTimeKind.Utc), exercises)]);

    private static string[] Pages(PlanillaArchivo file) => Regex.Matches(Encoding.ASCII.GetString(file.Contenido), @"stream\n([\s\S]*?)\nendstream")
        .Select(stream => string.Join(' ', Regex.Matches(stream.Groups[1].Value, @"<([0-9A-F]*)> Tj")
            .Select(text => Encoding.Latin1.GetString(Convert.FromHexString(text.Groups[1].Value))))).ToArray();
}
