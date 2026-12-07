using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Features.Routines;

namespace WorkoutAgentic.Api.Tests.Features.Routines;

public sealed class RoutineImportTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "workout-routines-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;
    public RoutineImportTests()
    {
        Directory.CreateDirectory(_directory);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={Path.Combine(_directory, "routines.db")}");
            builder.UseSetting("Auth:DataProtectionKeysPath", Path.Combine(_directory, "keys"));
            builder.ConfigureServices(services => services.AddScoped<IRoutinePdfReader, FakePdfReader>());
        });
    }

    internal static RoutineLayout ExampleLayout() => new([
        new("s0", "Día 1", [90, 260, 180], [36, 30, 30, 30], [
            new("day", 1, 0, 3, 1, "Día 1", new("#000000", "#FFFFFF", true)),
            new("header", 0, 0, 1, 3, "Rutina", new("#000000", "#FFFFFF", true)),
            new("exercise-a", 1, 1, 1, 1, "Press inclinado", new()),
            new("sets-a", 1, 2, 1, 1, "3 x 8 · RIR 2", new()),
            new("exercise-b", 2, 1, 1, 1, "Press inclinado", new()),
            new("sets-b", 2, 2, 1, 1, "Back off", new()),
        ])], []);

    private sealed class FakePdfReader : IRoutinePdfReader
    {
        public Task<RoutineLayout> ReadAsync(byte[] bytes, CancellationToken cancellationToken) => Task.FromResult(ExampleLayout());
    }

    private async Task<(HttpClient Client, int Student)> Login()
    {
        var client = await AuthTestClient.ForSeededStudent(_factory);
        var account = await client.GetFromJsonAsync<WorkoutAgentic.Api.Features.Auth.AccountView>("/api/auth/me");
        return (client, account!.StudentId);
    }

    private static async Task<RoutineView> Upload(HttpClient client, int student, byte[]? bytes = null, string name = "Rutina.pdf")
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes ?? "%PDF-1.4 fake fixture"u8.ToArray()), "file", name);
        var response = await client.PostAsync($"/api/rutinas/{student}/archivo", form);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RoutineView>())!;
    }

    [Fact]
    public async Task Import_ReviewAndConfirm_PreservesLayoutAndOriginalWithoutCreatingTrainingRows()
    {
        var (client, student) = await Login();
        using (client)
        {
            var preview = await Upload(client, student);
            Assert.False(preview.Confirmed);
            Assert.Empty((await client.GetFromJsonAsync<List<RoutineSummary>>($"/api/rutinas/{student}"))!);
            Assert.Equal(3, preview.Layout.Sheets[0].Cells.Single(c => c.Id == "day").RowSpan);
            Assert.Equal("#000000", preview.Layout.Sheets[0].Cells[0].Style.Background);
            var confirmed = await client.PostAsJsonAsync($"/api/rutinas/{student}/{preview.Id}/confirmar", new ConfirmRoutineRequest("Mi rutina", ["exercise-a", "exercise-b"]));
            confirmed.EnsureSuccessStatusCode();
            var routine = (await confirmed.Content.ReadFromJsonAsync<RoutineView>())!;
            Assert.True(routine.Confirmed);
            Assert.Equal("3 x 8 · RIR 2", routine.Layout.Sheets[0].Cells.Single(c => c.Id == "sets-a").Text);
            Assert.Equal(2, Assert.Single((await client.GetFromJsonAsync<List<RoutineSummary>>($"/api/rutinas/{student}"))!).ExerciseCount);
            Assert.Equal("%PDF-1.4 fake fixture"u8.ToArray(), await client.GetByteArrayAsync($"/api/rutinas/{student}/{preview.Id}/original"));
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CapturasDbContext>();
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Empty(await db.RegistrosParciales.ToListAsync());
        }
    }

    [Fact]
    public async Task Exercises_EnableMissingRows_PreservesPreviousNotesAndRejectsInvalidCells()
    {
        var (client, student) = await Login();
        using (client)
        {
            var routine = await Upload(client, student);
            var url = $"/api/rutinas/{student}/{routine.Id}";
            (await client.PostAsJsonAsync(url + "/confirmar", new ConfirmRoutineRequest("Rutina", ["exercise-a"]))).EnsureSuccessStatusCode();
            (await client.PutAsJsonAsync(url + "/semanas/2026-12-07/exercise-a", new SaveRoutineNoteRequest("Me dolió el hombro derecho", null))).EnsureSuccessStatusCode();
            var enabled = await client.PutAsJsonAsync(url + "/ejercicios", new EnableRoutineExercisesRequest(["exercise-b"]));
            enabled.EnsureSuccessStatusCode();
            var updated = (await enabled.Content.ReadFromJsonAsync<RoutineView>())!;
            Assert.Equal(new[] { "exercise-a", "exercise-b" }, updated.ExerciseIds);
            Assert.Equal("Me dolió el hombro derecho", Assert.Single((await client.GetFromJsonAsync<List<RoutineNoteView>>(url + "/semanas/2026-12-07"))!).Text);
            (await client.PutAsJsonAsync(url + "/semanas/2026-12-07/exercise-b", new SaveRoutineNoteRequest("Otra sesión, sin dolor", null))).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url + "/ejercicios", new EnableRoutineExercisesRequest(["missing"]))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/rutinas/{student + 1}/{routine.Id}/ejercicios", new EnableRoutineExercisesRequest(["exercise-b"]))).StatusCode);
            Assert.Equal("Press inclinado", updated.Layout.Sheets[0].Cells.Single(c => c.Id == "exercise-b").Text);
        }
    }

    [Fact]
    public async Task Notes_RepeatedExerciseNamesAndDifferentWeeks_StayIndependentAndRejectStaleUpdates()
    {
        var (client, student) = await Login();
        using (client)
        {
            var routine = await Upload(client, student);
            (await client.PostAsJsonAsync($"/api/rutinas/{student}/{routine.Id}/confirmar", new ConfirmRoutineRequest("Rutina", ["exercise-a", "exercise-b"]))).EnsureSuccessStatusCode();
            var url = $"/api/rutinas/{student}/{routine.Id}/semanas";
            var save = await client.PutAsJsonAsync(url + "/2026-11-30/exercise-a", new SaveRoutineNoteRequest("24 kg, RIR 2; no hice back off.", null));
            save.EnsureSuccessStatusCode();
            var note = (await save.Content.ReadFromJsonAsync<RoutineNoteView>())!;
            Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url + "/2026-11-30/exercise-a", new SaveRoutineNoteRequest("stale", null))).StatusCode);
            (await client.PutAsJsonAsync(url + "/2026-12-07/exercise-a", new SaveRoutineNoteRequest("26 kg", null))).EnsureSuccessStatusCode();
            (await client.PutAsJsonAsync(url + "/2026-11-30/exercise-b", new SaveRoutineNoteRequest("20 kg", null))).EnsureSuccessStatusCode();
            var notes = (await client.GetFromJsonAsync<List<RoutineNoteView>>(url + "/2026-11-30"))!;
            Assert.Equal(2, notes.Count);
            Assert.Equal(note.Text, notes.Single(n => n.ExerciseId == "exercise-a").Text);
            var update = await client.PutAsJsonAsync(url + "/2026-11-30/exercise-a", new SaveRoutineNoteRequest("", note.Revision));
            update.EnsureSuccessStatusCode();
            Assert.Empty((await update.Content.ReadFromJsonAsync<RoutineNoteView>())!.Text);
            Assert.Equal(2, (await client.GetFromJsonAsync<List<string>>(url))!.Count);
        }
    }

    [Fact]
    public async Task Import_RequiresOwnerCsrfAndValidExerciseSelection()
    {
        var (client, student) = await Login();
        using (client)
        {
            var routine = await Upload(client, student);
            var url = $"/api/rutinas/{student}/{routine.Id}";
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url + "/confirmar", new ConfirmRoutineRequest("Rutina", ["missing"]))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/rutinas/{student}/999999")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/rutinas/{student + 1}/{routine.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(url + "/semanas/2026-11-30/exercise-a", new SaveRoutineNoteRequest("draft", null))).StatusCode);
            client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url + "/confirmar", new ConfirmRoutineRequest("Rutina", ["exercise-a"]))).StatusCode);
            using var anonymous = AuthTestClient.Anonymous(_factory);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(url + "/original")).StatusCode);
        }
    }

    [Fact]
    public async Task Notes_InvalidWeekAndUnknownAnchor_DoNotCreateRecords()
    {
        var (client, student) = await Login();
        using (client)
        {
            var routine = await Upload(client, student);
            (await client.PostAsJsonAsync($"/api/rutinas/{student}/{routine.Id}/confirmar", new ConfirmRoutineRequest("Rutina", ["exercise-a"]))).EnsureSuccessStatusCode();
            var url = $"/api/rutinas/{student}/{routine.Id}/semanas";
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url + "/2026-12-01/exercise-a", new SaveRoutineNoteRequest("invalid", null))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(url + "/2026-11-30/exercise-b", new SaveRoutineNoteRequest("unknown", null))).StatusCode);
            Assert.Empty((await client.GetFromJsonAsync<List<RoutineNoteView>>(url + "/2026-11-30"))!);
        }
    }

    internal static byte[] Zip(params (string Path, string Xml)[] parts)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            foreach (var (path, xml) in parts)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open(), Encoding.UTF8);
                writer.Write(xml);
            }
        return stream.ToArray();
    }

    [Fact]
    public void Excel_MergedCellsStylesAndRepeatedNames_PreservesLiteralStructure()
    {
        var bytes = Zip(
            ("xl/workbook.xml", """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Semana 1" sheetId="1" r:id="r1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", """<Relationships><Relationship Id="r1" Target="worksheets/sheet1.xml"/></Relationships>"""),
            ("xl/styles.xml", """<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts><font><b/><color rgb="FFFFFFFF"/><sz val="12"/></font></fonts><fills><fill><patternFill><fgColor rgb="FF202830"/></patternFill></fill></fills><cellXfs><xf fontId="0" fillId="0"/></cellXfs></styleSheet>"""),
            ("xl/worksheets/sheet1.xml", """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cols><col min="1" max="2" width="22"/></cols><sheetData><row r="1" ht="30"><c r="A1" t="inlineStr"><is><t>Press inclinado</t></is></c></row><row r="2"><c r="B2" t="inlineStr"><is><t>3 x 8 · RIR 2</t></is></c></row><row r="3"><c r="A3" t="inlineStr"><is><t>Press inclinado</t></is></c><c r="B3"><f>1+2</f><v>3</v></c></row></sheetData><mergeCells><mergeCell ref="A1:A2"/></mergeCells></worksheet>"""));
        var layout = OfficeRoutineReader.Read(bytes, ".xlsx");
        RoutineFormat.Validate(layout);
        var sheet = Assert.Single(layout.Sheets);
        Assert.Equal("Semana 1", sheet.Name);
        Assert.Equal(2, sheet.Cells[0].RowSpan);
        Assert.Equal("#202830", sheet.Cells[0].Style.Background);
        Assert.True(sheet.Cells[0].Style.Bold);
        Assert.Equal(2, sheet.Cells.Count(c => c.Text == "Press inclinado"));
        Assert.Equal("3", sheet.Cells.Single(c => c.Row == 2 && c.Column == 1).Text);
        Assert.Equal(40, sheet.RowHeights[0]);
    }

    [Fact]
    public void Word_VerticalAndHorizontalMerges_PreservesGroups()
    {
        var bytes = Zip(("word/document.xml", """<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:tbl><w:tblGrid><w:gridCol w:w="1500"/><w:gridCol w:w="3000"/></w:tblGrid><w:tr><w:tc><w:tcPr><w:vMerge w:val="restart"/></w:tcPr><w:p><w:r><w:t>Día 1</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Press</w:t></w:r></w:p></w:tc></w:tr><w:tr><w:tc><w:tcPr><w:vMerge/></w:tcPr><w:p/></w:tc><w:tc><w:p><w:r><w:t>Remo</w:t></w:r></w:p></w:tc></w:tr></w:tbl></w:body></w:document>"""));
        var layout = OfficeRoutineReader.Read(bytes, ".docx");
        RoutineFormat.Validate(layout);
        Assert.Equal(2, layout.Sheets[0].Cells[0].RowSpan);
        Assert.Equal(new[] { "Día 1", "Press", "Remo" }, layout.Sheets[0].Cells.Select(c => c.Text));
    }

    [Theory]
    [InlineData("http://docs.google.com/spreadsheets/d/12345678901/edit")]
    [InlineData("https://docs.google.com.attacker.test/spreadsheets/d/12345678901/edit")]
    [InlineData("https://127.0.0.1/file/d/12345678901")]
    [InlineData("https://docs.google.com:8443/spreadsheets/d/12345678901/edit")]
    public void Drive_UnexpectedDestination_RejectsBeforeNetwork(string url) => Assert.Throws<RoutineImportException>(() => DriveRoutineSource.Resolve(url));

    [Fact]
    public void Drive_SpreadsheetLink_ExportsCompleteWorkbookAndRestrictsRedirects()
    {
        var uri = DriveRoutineSource.Resolve("https://docs.google.com/spreadsheets/d/12345678901/edit?gid=123#gid=123");
        Assert.Equal("https://docs.google.com/spreadsheets/d/12345678901/export?format=xlsx", uri.AbsoluteUri);
        Assert.False(DriveRoutineSource.AllowedDownload(new Uri("https://accounts.google.com/login")));
        Assert.False(DriveRoutineSource.AllowedDownload(new Uri("https://googleusercontent.com.attacker.test/file")));
    }

    [Fact]
    public void Layout_OverlappingOrUnsafeStyles_RejectsBeforePersistence()
    {
        var layout = ExampleLayout();
        layout.Sheets[0].Cells.Add(layout.Sheets[0].Cells[0] with { Id = "overlap" });
        Assert.Throws<RoutineImportException>(() => RoutineFormat.Validate(layout));
        layout.Sheets[0].Cells.RemoveAt(layout.Sheets[0].Cells.Count - 1);
        layout.Sheets[0].Cells[0] = layout.Sheets[0].Cells[0] with { Style = new RoutineCellStyle("url(https://attacker.test)") };
        Assert.Throws<RoutineImportException>(() => RoutineFormat.Validate(layout));
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, true); } catch (IOException) { }
    }
}
