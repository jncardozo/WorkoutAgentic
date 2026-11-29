using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.Auth;
using WorkoutAgentic.Api.Features.PlanillaApi;

namespace WorkoutAgentic.Api.Tests.Features.PlanillaApi;

public sealed class WeeklyReportTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"wa-weekly-{Guid.NewGuid():N}");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly RecordingProvider _provider = new();

    public WeeklyReportTests()
    {
        Directory.CreateDirectory(_directory);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={Path.Combine(_directory, "weekly.db")}");
            builder.UseSetting("Auth:DataProtectionKeysPath", Path.Combine(_directory, "keys"));
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IHttpClientFactory>(_provider);
                services.PostConfigure<EmailDeliveryOptions>(options =>
                { options.Provider = "brevo"; options.ApiKey = "test-only"; options.FromAddress = "sender@example.test"; });
            });
        });
    }

    private async Task<(HttpClient Client, int StudentId)> Login(string email = "weekly@example.test", bool accept = true)
    {
        var client = AuthTestClient.Anonymous(_factory);
        await AuthTestClient.RefreshCsrf(client);
        var response = await client.PostAsJsonAsync("/api/alumnos", new RegisterRequest("Alumno semanal", email, AuthTestClient.Password));
        response.EnsureSuccessStatusCode();
        var account = (await response.Content.ReadFromJsonAsync<AccountView>())!;
        (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, AuthTestClient.Password))).EnsureSuccessStatusCode();
        await AuthTestClient.RefreshCsrf(client);
        if (accept) await AuthTestClient.AcceptAgreement(client);
        return (client, account.StudentId);
    }

    private async Task<PlanillaConfirmada> Seed(int studentId, string confirmed, bool deleted = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CapturasDbContext>();
        var plan = new PlanillaConfirmada
        {
            AlumnoId = studentId, Name = "Entrenamiento de piernas", ConfirmadaUtc = DateTime.Parse(confirmed).ToUniversalTime(),
            DeletedUtc = deleted ? DateTime.UtcNow : null,
            Sesion = new() { AlumnoId = studentId, Estado = EstadoSesionCaptura.Confirmada, UltimaActividadUtc = DateTime.UtcNow },
            Filas = [new() { Orden = 1, EjercicioCanonical = "Sentadilla con barra", NroSerie = 1, Reps = 10, PesoKg = 40, Unidad = Unidad.Kg, Comments = "efectiva", Observations = "Sin molestias" }],
        };
        db.PlanillasConfirmadas.Add(plan);
        await db.SaveChangesAsync();
        return plan;
    }

    [Fact]
    public async Task WeeklyRead_ArgentinaBoundaries_OnlyIncludesOwnVisibleConfirmedTrainings()
    {
        var (client, studentId) = await Login();
        using (client)
        {
            await Seed(studentId, "2026-11-23T02:59:59Z");
            var first = await Seed(studentId, "2026-11-23T03:00:00Z");
            var last = await Seed(studentId, "2026-11-30T02:59:59Z");
            await Seed(studentId, "2026-11-30T03:00:00Z");
            await Seed(studentId, "2026-11-25T12:00:00Z", deleted: true);
            var (other, otherId) = await Login("another@example.test");
            using (other) { await Seed(otherId, "2026-11-25T12:00:00Z"); }
            var report = (await client.GetFromJsonAsync<WeeklyReportView>($"/api/planillas/semanal/{studentId}/2026-11-23"))!;
            Assert.Equal("2026-11-29", report.WeekEnd);
            Assert.Equal(new[] { first.Id, last.Id }, report.Trainings.Select(training => training.Id));
            Assert.Null(report.Trainings[0].Exercises[0].MuscleGroup);
            Assert.Equal("Sin molestias", report.Trainings[0].Exercises[0].Rows[0].Observations);
        }
    }

    [Fact]
    public async Task GroupMetadata_ExplicitAssignment_PersistsAcrossWeeksWithoutChangingSnapshot()
    {
        var (client, studentId) = await Login();
        using (client)
        {
            var plan = await Seed(studentId, "2026-11-26T15:00:00Z");
            await Seed(studentId, "2026-11-19T15:00:00Z");
            var before = await client.GetByteArrayAsync($"/api/planillas/confirmadas/{plan.Id}/pdf?alumnoId={studentId}");
            (await client.PutAsJsonAsync($"/api/planillas/grupos-musculares/{studentId}", new ExerciseGroupRequest(" sentadilla  CON BARRA ", "  Piernas  "))).EnsureSuccessStatusCode();
            foreach (var week in new[] { "2026-11-16", "2026-11-23" })
            {
                var report = (await client.GetFromJsonAsync<WeeklyReportView>($"/api/planillas/semanal/{studentId}/{week}"))!;
                Assert.Equal("Piernas", report.Trainings[0].Exercises[0].MuscleGroup);
            }
            Assert.Equal(before, await client.GetByteArrayAsync($"/api/planillas/confirmadas/{plan.Id}/pdf?alumnoId={studentId}"));
            (await client.PutAsJsonAsync($"/api/planillas/grupos-musculares/{studentId}", new ExerciseGroupRequest("Sentadilla con barra", null))).EnsureSuccessStatusCode();
            var cleared = (await client.GetFromJsonAsync<WeeklyReportView>($"/api/planillas/semanal/{studentId}/2026-11-23"))!;
            Assert.Null(cleared.Trainings[0].Exercises[0].MuscleGroup);
            using var scope = _factory.Services.CreateScope();
            Assert.False(scope.ServiceProvider.GetRequiredService<CapturasDbContext>().Database.HasPendingModelChanges());
        }
    }

    [Fact]
    public async Task WeeklyEmail_SimulatedProvider_AttachesExactlyTheDownloadedPdf()
    {
        var (client, studentId) = await Login();
        using (client)
        {
            await Seed(studentId, "2026-11-26T15:00:00Z");
            var pdf = await client.GetByteArrayAsync($"/api/planillas/semanal/{studentId}/2026-11-23/pdf");
            var response = await client.PostAsJsonAsync($"/api/planillas/semanal/{studentId}/2026-11-23/correo", new WeeklyEmailRequest("qa@example.test"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var message = JsonDocument.Parse(_provider.Body!);
            Assert.Equal("qa@example.test", message.RootElement.GetProperty("to")[0].GetProperty("email").GetString());
            var attachment = message.RootElement.GetProperty("attachment")[0];
            Assert.Equal("reporte-semanal-2026-11-23.pdf", attachment.GetProperty("name").GetString());
            Assert.Equal(pdf, Convert.FromBase64String(attachment.GetProperty("content").GetString()!));
            _provider.Status = HttpStatusCode.BadGateway;
            Assert.Equal(HttpStatusCode.BadGateway, (await client.PostAsJsonAsync($"/api/planillas/semanal/{studentId}/2026-11-23/correo", new WeeklyEmailRequest("qa@example.test"))).StatusCode);
        }
    }

    [Fact]
    public async Task WeeklyEndpoints_RejectForeignStudentMissingAgreementAndMissingCsrf()
    {
        var (owner, studentId) = await Login();
        using (owner)
        {
            await Seed(studentId, "2026-11-26T15:00:00Z");
            var (other, otherId) = await Login("other@example.test");
            using (other)
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/planillas/semanal/{studentId}/2026-11-23")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/planillas/semanal/{studentId}/2026-11-23/pdf")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync($"/api/planillas/semanal/{studentId}/2026-11-23/correo", new WeeklyEmailRequest("qa@example.test"))).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync($"/api/planillas/grupos-musculares/{studentId}", new ExerciseGroupRequest("Sentadilla con barra", "Ajeno"))).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/planillas/grupos-musculares/{otherId}", new ExerciseGroupRequest("Sentadilla con barra", "Ajeno"))).StatusCode);
            }
            var (unaccepted, unacceptedId) = await Login("unaccepted@example.test", accept: false);
            using (unaccepted) Assert.Equal(HttpStatusCode.Forbidden, (await unaccepted.GetAsync($"/api/planillas/semanal/{unacceptedId}/2026-11-23")).StatusCode);
            owner.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/planillas/semanal/{studentId}/2026-11-23/correo", new WeeklyEmailRequest("qa@example.test"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync($"/api/planillas/grupos-musculares/{studentId}", new ExerciseGroupRequest("Sentadilla con barra", "Piernas"))).StatusCode);
        }
        Assert.Equal(0, _provider.Calls);
    }

    [Fact]
    public async Task WeeklyEndpoints_InvalidRequestsAndEmptyWeek_DoNotSendEmail()
    {
        var (client, studentId) = await Login();
        using (client)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/planillas/semanal/{studentId}/2026-11-24")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/planillas/semanal/{studentId}/2026-11-23/pdf")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/planillas/semanal/{studentId}/2026-11-23/correo", new WeeklyEmailRequest("qa@example.test"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/planillas/semanal/{studentId}/2026-11-23/correo", new WeeklyEmailRequest("invalid"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/planillas/grupos-musculares/{studentId}", new ExerciseGroupRequest("Sentadilla", "Piernas\nEspalda"))).StatusCode);
        }
        Assert.Equal(0, _provider.Calls);
    }

    [Fact]
    public void WeeklyPdf_LongNotes_PaginatesAndPreservesAllTrainingData()
    {
        var notes = string.Join(' ', Enumerable.Repeat("Observación extensa de esta serie.", 150)) + " FINAL_NOTA";
        var report = new WeeklyReportView("2026-11-23", "2026-11-29", [
            new(1, "Entrenamiento de piernas", new DateTime(2026, 11, 26, 15, 0, 0, DateTimeKind.Utc), [
                new("Sentadilla con barra", "Piernas", [new(1, "Sentadilla con barra", 1, 10, 40, "Kg", null, false, "efectiva", notes)])]),
            new(2, "Espalda y bíceps", new DateTime(2026, 11, 27, 15, 0, 0, DateTimeKind.Utc), [
                new("Dominadas", null, [new(1, "Dominadas", 1, 8, null, "PesoCorporal", null, false)])]),
        ]);
        var file = PlanillaArchivoFactory.WeeklyPdf(report);
        var pdf = Encoding.ASCII.GetString(file.Contenido);
        var content = string.Join(' ', Regex.Matches(pdf, @"<([0-9A-F]+)> Tj").Select(match => Encoding.Latin1.GetString(Convert.FromHexString(match.Groups[1].Value))));
        Assert.Contains("FINAL_NOTA", content);
        Assert.Contains("Sin especificar", content);
        Assert.Contains("Al cuerpo", content);
        Assert.Contains("Espalda y bíceps", content);
        Assert.True(Regex.Matches(pdf, @"/Type /Page /Parent").Count >= 3);
        if (Environment.GetEnvironmentVariable("WA_EXPORT_REVIEW_DIR") is { Length: > 0 } directory)
        { Directory.CreateDirectory(directory); File.WriteAllBytes(Path.Combine(directory, "weekly-report.pdf"), file.Contenido); }
    }

    private sealed class RecordingProvider : HttpMessageHandler, IHttpClientFactory
    {
        public string? Body { get; private set; }
        public int Calls { get; private set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.Created;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        { Calls++; Body = await request.Content!.ReadAsStringAsync(cancellationToken); return new(Status); }
    }

    public void Dispose()
    { _factory.Dispose(); _provider.Dispose(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(_directory, recursive: true); }
}
