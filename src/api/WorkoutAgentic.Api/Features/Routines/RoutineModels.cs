using System.Text.Json;
using System.Text.RegularExpressions;

namespace WorkoutAgentic.Api.Features.Routines;

public sealed class ImportedRoutine
{
    public int Id { get; set; }
    public int StudentId { get; set; }
    public string Name { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Original { get; set; } = [];
    public string LayoutJson { get; set; } = "";
    public string ExerciseIdsJson { get; set; } = "[]";
    public bool Confirmed { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class RoutineNote
{
    public int Id { get; set; }
    public int RoutineId { get; set; }
    public ImportedRoutine Routine { get; set; } = null!;
    public string ExerciseId { get; set; } = "";
    public string WeekStart { get; set; } = "";
    public string Text { get; set; } = "";
    public string Revision { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed record RoutineLayout(List<RoutineSheet> Sheets, List<string> Warnings);
public sealed record RoutineSheet(string Id, string Name, List<double> ColumnWidths, List<double> RowHeights, List<RoutineCell> Cells);
public sealed record RoutineCell(string Id, int Row, int Column, int RowSpan, int ColumnSpan, string Text, RoutineCellStyle Style);
public sealed record RoutineCellStyle(string? Background = null, string? Color = null, bool Bold = false,
    bool Italic = false, double FontSize = 14, string Align = "left", string? FontFamily = null,
    string? BorderTop = null, string? BorderRight = null, string? BorderBottom = null, string? BorderLeft = null);
public sealed record RoutineSummary(int Id, string Name, string FileName, DateTime CreatedUtc, int ExerciseCount);
public sealed record RoutineView(int Id, string Name, string FileName, bool Confirmed, RoutineLayout Layout, List<string> ExerciseIds);
public sealed record ConfirmRoutineRequest(string? Name, List<string>? ExerciseIds);
public sealed record EnableRoutineExercisesRequest(List<string>? ExerciseIds);
public sealed record DriveImportRequest(string? Url);
public sealed record SaveRoutineNoteRequest(string? Text, string? Revision);
public sealed record RoutineNoteView(string ExerciseId, string WeekStart, string Text, string Revision, DateTime UpdatedUtc);

internal sealed class RoutineImportException(string message, int status = 422) : Exception(message)
{
    public int Status { get; } = status;
}

internal static partial class RoutineFormat
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const int MaxBytes = 10 * 1024 * 1024;
    public static RoutineLayout Read(ImportedRoutine routine) => JsonSerializer.Deserialize<RoutineLayout>(routine.LayoutJson, Json)!;
    public static List<string> Exercises(ImportedRoutine routine) => JsonSerializer.Deserialize<List<string>>(routine.ExerciseIdsJson, Json)!;
    public static RoutineView View(ImportedRoutine routine) => new(routine.Id, routine.Name, routine.FileName,
        routine.Confirmed, Read(routine), Exercises(routine));
    public static RoutineNoteView View(RoutineNote note) => new(note.ExerciseId, note.WeekStart, note.Text, note.Revision, note.UpdatedUtc);

    public static void Validate(RoutineLayout? layout)
    {
        if (layout?.Sheets is not { Count: > 0 and <= 20 } || layout.Warnings is null)
            throw new RoutineImportException("No pudimos reconocer una grilla. Revisá el archivo original.");
        var ids = new HashSet<string>();
        var sheetIds = new HashSet<string>();
        var totalCells = 0;
        foreach (var sheet in layout.Sheets)
        {
            if (sheet is null || string.IsNullOrWhiteSpace(sheet.Id) || !sheetIds.Add(sheet.Id)
                || sheet.Name is null || sheet.ColumnWidths is not { Count: > 0 and <= 60 }
                || sheet.RowHeights is not { Count: > 0 and <= 1500 } || sheet.Cells is null)
                throw new RoutineImportException("La grilla excede los límites o tiene una estructura inválida.");
            if (sheet.ColumnWidths.Any(w => !double.IsFinite(w) || w is < 20 or > 800)
                || sheet.RowHeights.Any(h => !double.IsFinite(h) || h is < 16 or > 600))
                throw new RoutineImportException("Las dimensiones de la grilla no son válidas.");
            var occupied = new HashSet<(int, int)>();
            foreach (var cell in sheet.Cells)
            {
                if (++totalCells > 20000 || cell is null || cell.Id is null || !IdPattern().IsMatch(cell.Id)
                    || !ids.Add(cell.Id) || cell.Text is null || cell.Text.Length > 12000 || cell.Style is null
                    || cell.Row < 0 || cell.Column < 0 || cell.RowSpan < 1 || cell.ColumnSpan < 1
                    || cell.RowSpan > sheet.RowHeights.Count || cell.ColumnSpan > sheet.ColumnWidths.Count
                    || cell.Row + cell.RowSpan > sheet.RowHeights.Count || cell.Column + cell.ColumnSpan > sheet.ColumnWidths.Count)
                    throw new RoutineImportException("La grilla tiene celdas inválidas o demasiado contenido.");
                for (var r = cell.Row; r < cell.Row + cell.RowSpan; r++)
                    for (var c = cell.Column; c < cell.Column + cell.ColumnSpan; c++)
                        if (!occupied.Add((r, c))) throw new RoutineImportException("Hay celdas superpuestas. Revisá el archivo original.");
                var s = cell.Style;
                if (!ValidColor(s.Background) || !ValidColor(s.Color) || !ValidColor(s.BorderTop) || !ValidColor(s.BorderRight)
                    || !ValidColor(s.BorderBottom) || !ValidColor(s.BorderLeft)
                    || !double.IsFinite(s.FontSize) || s.FontSize is < 8 or > 48 || s.Align is not ("left" or "center" or "right")
                    || (s.FontFamily is not null && !FontPattern().IsMatch(s.FontFamily)))
                    throw new RoutineImportException("El formato de una celda no es válido.");
            }
        }
        if (!layout.Sheets.Any(s => s.Cells.Any(c => !string.IsNullOrWhiteSpace(c.Text))))
            throw new RoutineImportException("El archivo no tiene texto legible para importar.");
    }
    private static bool ValidColor(string? color) => color is null || ColorPattern().IsMatch(color);
    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorPattern();
    [GeneratedRegex("^[a-zA-Z0-9 ,_-]{1,80}$")]
    private static partial Regex FontPattern();
    [GeneratedRegex("^[a-zA-Z0-9_-]{1,100}$")]
    private static partial Regex IdPattern();
}
