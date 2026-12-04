using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.CapturaSesion;
using WorkoutAgentic.Api.Features.CapturaTexto;
using WorkoutAgentic.Api.Features.Nlu;
using WorkoutAgentic.Api.Features.PlanillaApi;

namespace WorkoutAgentic.Api.Tests.Features.CapturaTexto;

// Tests de integración del POST /api/capturas/{id}/texto (ADR-0009):
// WebApplicationFactory + BD efímera. El NLU es SINTÉTICO (guion texto →
// análisis): no se llama a proveedores externos; el resto del pipeline
// (servicio de sesión, catálogo, vistas) corre real.
public partial class CapturaTextoEndpointTests : IDisposable
{

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebApplicationFactory<Program> _factory;
    private readonly NluDePrueba _nlu = new();

    // BD efímera por instancia (per test): el DbInitializer del host corre
    // Migrate() sobre un archivo exclusivo, igual que en PlanillaApi tests.
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"wa-cap-{Guid.NewGuid():N}.db");

    public CapturaTextoEndpointTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={_dbPath}");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMensajesNlu>();
                services.AddSingleton<IMensajesNlu>(_nlu);
            });
        });
    }

    public void Dispose()
    {
        _factory.Dispose();

        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
        {
            var file = _dbPath + suffix;
            if (File.Exists(file))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                }
                catch (IOException)
                {
                    // best effort: el archivo queda en %TEMP%.
                }
            }
        }
    }

    [Fact]
    public async Task CapturarTexto_WithEmptyText_Returns400AndDoesNotConsultNlu()
    {
        var response = await (await Client()).PostAsJsonAsync("/api/capturas/1/texto", new { texto = "   " }, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal("Texto requerido", problem.GetProperty("title").GetString());
        Assert.Equal(0, _nlu.Consultas);
        Assert.Equal(0, await SesionesEnDbAsync());
    }

    [Fact]
    public async Task CapturarTexto_WithForeignAlumno_Returns403WithoutCreatingSession()
    {
        // Guion cargado a propósito: si el borde consultara el NLU, el test
        // fallaría (Consultas > 0).
        _nlu.Guion("prensa 8 con 45", AnalisisAlta(1, "Prensa de pierna", "prensa 8 con 45"));

        var response = await (await Client()).PostAsJsonAsync("/api/capturas/4242/texto", new { texto = "prensa 8 con 45" }, JsonOptions);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        // No se consulta el NLU ni se deja estado: el borde valida primero.
        Assert.Equal(0, _nlu.Consultas);
        Assert.Equal(0, await SesionesEnDbAsync());
    }

    [Fact]
    public async Task CapturarTexto_WithLoteBase_CreaFilasYDejaDatosDeSerieVacios()
    {
        var (alumnoId, ejercicioId, canonico) = await SeedAlumnoConEjercicioAsync("Prensa (prueba)");
        _nlu.Guion("prensa 4 series", AnalisisAlta(ejercicioId, canonico, texto: "prensa 4 series", cantidadSeries: 4));

        var response = await (await Client()).PostAsJsonAsync($"/api/capturas/{alumnoId}/texto", new { texto = "prensa 4 series" }, JsonOptions);
        var body = Deserialize(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"Anotadas 4 series de {canonico} (1 a 4)", body.MensajeAlumno);
        var sesion = body.Respuesta.Sesion!;
        Assert.Equal("EnCurso", sesion.Estado);
        Assert.Equal(canonico, sesion.EjercicioActivoNombre);
        // Lote base (ADR-0013): 4 filas con solo ejercicio y serie; los datos
        // de serie quedan null para completarse después.
        Assert.Equal(4, sesion.Filas!.Count);
        Assert.All(sesion.Filas, fila =>
        {
            Assert.Null(fila.Reps);
            Assert.Null(fila.PesoKg);
            Assert.Equal(canonico, fila.EjercicioCanonico);
        });
        Assert.Equal(5, sesion.OrdenSerieSiguiente);

        // La sesión creada es la misma que devuelve la vista de planilla.
        var sesionIdDb = await ConDbAsync(async db =>
            (await db.SesionesCaptura.AsNoTracking().SingleAsync(s => s.AlumnoId == alumnoId)).Id);
        Assert.Equal(sesionIdDb, sesion.Id);
    }

    [Fact]
    public async Task CapturarTexto_WithSeriesSinEjercicio_EnseniaLaReglaYNoTocaEstado()
    {
        var alumnoId = await SeedAlumnoAsync();
        _nlu.Guion("3 series de 12", AnalisisSeriesSinEjercicio("3 series de 12"));

        var response = await (await Client()).PostAsJsonAsync($"/api/capturas/{alumnoId}/texto", new { texto = "3 series de 12" }, JsonOptions);
        var body = Deserialize(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TextosBot.FueraDeRegla, body.MensajeAlumno);
        var sesion = body.Respuesta.Sesion!;
        Assert.Equal("EnCurso", sesion.Estado);
        Assert.Null(sesion.Aclaracion);
        Assert.False(sesion.ResumeRequired);
        Assert.True(sesion.InactivityExpiresUtc > DateTime.UtcNow);
        // Fuera de la regla: nadie cambió el estado ni se apoyó en el activo.
        Assert.Null(sesion.EjercicioActivoNombre);
        Assert.Empty(sesion.Filas);
        Assert.Equal(1, sesion.OrdenSerieSiguiente);
    }

    [Fact]
    public async Task CapturarTexto_WhenAnalysisFails_Returns503WithoutTouchingState()
    {
        var alumnoId = await SeedAlumnoAsync();
        _nlu.Guion("garabato", null); // null = etapa de análisis falló

        var response = await (await Client()).PostAsJsonAsync($"/api/capturas/{alumnoId}/texto", new { texto = "garabato" }, JsonOptions);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal("No pudimos interpretar la captura", problem.GetProperty("title").GetString());
        // Nada se aplicó: ni sesión ni filas (regla madre de etapas separadas).
        Assert.Equal(0, await SesionesEnDbAsync());
    }

    [Fact]
    public async Task CapturarTexto_WithClasificacionFallida_RespondsSinTocarEstado()
    {
        var alumnoId = await SeedAlumnoAsync();
        _nlu.Guion("no entiendo nada", new AnalisisCaptura(
            "no entiendo nada",
            ClasificacionIntent.Fallo("No salió la clasificación"),
            Entidades: null,
            ResolucionEjercicio: null));

        var response = await (await Client()).PostAsJsonAsync($"/api/capturas/{alumnoId}/texto", new { texto = "no entiendo nada" }, JsonOptions);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal("capture_analysis_unavailable", problem.GetProperty("code").GetString());
        Assert.Equal(0, await SesionesEnDbAsync());
    }

    [Fact]
    public async Task CapturarTexto_WithSeguirOnExpirada_ReanudaLaSesion()
    {
        var alumnoId = await SeedAlumnoConSesionExpiradaAsync();
        var response = await (await Client()).PostAsJsonAsync($"/api/capturas/{alumnoId}/texto", new { texto = "seguir" }, JsonOptions);
        var body = Deserialize(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TextosBot.Seguimos, body.MensajeAlumno);
        var sesion = body.Respuesta.Sesion!;
        Assert.Equal("EnCurso", sesion.Estado);
        Assert.Null(sesion.Aclaracion);
        Assert.Equal(0, _nlu.Consultas);
        Assert.Equal(0, await ConDbAsync(db => db.CaptureUsage.CountAsync()));
    }

    [Fact]
    public async Task Capture_ResumeWithExhaustedBudget_PreservesPendingClarificationAndRows()
    {
        using var host = _factory.WithWebHostBuilder(builder => builder.UseSetting("CaptureLimits:DailyRequestsPerStudent", "1"));
        using var client = await AuthTestClient.ForSeededStudent(host);
        var previousActivity = DateTime.UtcNow.AddHours(-3);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CapturasDbContext>();
            db.CaptureUsage.Add(new() { Scope = "student:1", DayUtc = DateTime.UtcNow.Date, Requests = 1 });
            db.SesionesCaptura.Add(new()
            {
                AlumnoId = 1, Estado = EstadoSesionCaptura.Expirada, UltimaActividadUtc = previousActivity,
                AclaracionPendiente = new() { Campo = "ejercicio", ExpiraUtc = DateTime.UtcNow.AddHours(21), Reintento = 1 },
                Registros = [new() { NroSerie = 1, EjercicioCrudo = "Jalón", Reps = 12, PesoKg = 75, Unidad = Unidad.Kg }],
            });
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = " SEGUIR " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = Deserialize(await response.Content.ReadAsStringAsync());
        Assert.Equal("EsperandoAclaracion", body.Respuesta.Sesion!.Estado);
        Assert.Equal("ejercicio", body.Respuesta.Sesion.Aclaracion!.Campo);
        var row = Assert.Single(body.Respuesta.Sesion.Filas);
        Assert.Equal(12, row.Reps);
        Assert.Equal(75, row.PesoKg);
        Assert.Equal(0, _nlu.Consultas);
        using var checkScope = host.Services.CreateScope();
        Assert.Equal(1, (await checkScope.ServiceProvider.GetRequiredService<CapturasDbContext>().CaptureUsage.SingleAsync()).Requests);
        // Una retoma repetida después del éxito tampoco responde a la aclaración.
        var repeated = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = "seguir" });
        var repeatedBody = Deserialize(await repeated.Content.ReadAsStringAsync());
        Assert.Equal(TextosBot.SeguimosConPendiente, repeatedBody.MensajeAlumno);
        Assert.Equal(1, repeatedBody.Respuesta.Sesion!.Aclaracion!.Reintento);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_AnalysisFailure_PreservesExistingSessionRowsAndClarification(bool missingEntities)
    {
        using var client = await Client();
        var previousActivity = DateTime.UtcNow.AddMinutes(-10);
        await ConDbAsync(async db =>
        {
            db.SesionesCaptura.Add(new()
            {
                AlumnoId = 1, Estado = EstadoSesionCaptura.EsperandoAclaracion, UltimaActividadUtc = previousActivity,
                RowVersion = 7,
                AclaracionPendiente = new() { Campo = "ejercicio", Reintento = 1, ExpiraUtc = DateTime.UtcNow.AddHours(20) },
                Registros = [new() { EjercicioCrudo = "Jalón", NroSerie = 1, Reps = 12, PesoKg = 75, Unidad = Unidad.Kg }],
            });
            await db.SaveChangesAsync();
            return true;
        });
        _nlu.Guion("Texto pendiente", new("Texto pendiente", missingEntities
            ? Clasif(IntentoCaptura.CargaEjercicio) : ClasificacionIntent.Fallo("Timeout del proveedor"), null, null));

        var response = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = "Texto pendiente" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await ConDbAsync(async db =>
        {
            var session = await db.SesionesCaptura.Include(s => s.AclaracionPendiente).Include(s => s.Registros).SingleAsync();
            Assert.Equal(EstadoSesionCaptura.EsperandoAclaracion, session.Estado);
            Assert.Equal(previousActivity, session.UltimaActividadUtc);
            Assert.Equal(7, session.RowVersion);
            Assert.Equal(1, session.AclaracionPendiente!.Reintento);
            var row = Assert.Single(session.Registros);
            Assert.Equal(12, row.Reps); Assert.Equal(75, row.PesoKg);
            return true;
        });
    }

    [Fact]
    public async Task Capture_ExcessiveText_IsRejectedBeforeNluOrUsageReservation()
    {
        using var limited = _factory.WithWebHostBuilder(builder => builder.UseSetting("CaptureLimits:MaxTextLength", "100"));
        using var client = await AuthTestClient.ForSeededStudent(limited);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = new string('a', 101) })).StatusCode);
        Assert.Equal(0, _nlu.Consultas);
        using var scope = limited.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CapturasDbContext>();
        Assert.Equal(0, await db.CaptureUsage.CountAsync());
        Assert.Equal(0, await db.SesionesCaptura.CountAsync());
    }

    [Fact]
    public async Task Capture_DailyLimitSurvivesRestart_AndAllowsManualEditingAndConfirmation()
    {
        const string text = "Prensa 3 series";
        _nlu.Guion(text, AnalisisAlta(1, "Prensa", text, 3));
        using (var firstHost = _factory.WithWebHostBuilder(builder => builder.UseSetting("CaptureLimits:DailyRequestsPerStudent", "1")))
        {
            using var client = await AuthTestClient.ForSeededStudent(firstHost);
            (await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = text })).EnsureSuccessStatusCode();
        }
        using var nextHost = _factory.WithWebHostBuilder(builder => builder.UseSetting("CaptureLimits:DailyRequestsPerStudent", "1"));
        using var next = await AuthTestClient.ForSeededStudent(nextHost);
        var rejected = await next.PostAsJsonAsync("/api/capturas/1/texto", new { texto = text });
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.NotNull(rejected.Headers.RetryAfter);
        Assert.Equal(1, _nlu.Consultas);
        int rowId;
        using (var scope = nextHost.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CapturasDbContext>();
            Assert.Equal(3, await db.RegistrosParciales.CountAsync());
            Assert.Equal(1, (await db.CaptureUsage.SingleAsync(u => u.Scope == "global")).Requests);
            rowId = await db.RegistrosParciales.Select(r => r.Id).FirstAsync();
        }
        (await next.PutAsJsonAsync($"/api/planillas/filas/{rowId}", new ComandoEdicionFila(null, "Prensa", 1, 10, 50, "Kg", null))).EnsureSuccessStatusCode();
        (await next.PostAsJsonAsync("/api/planillas/confirmar", new { alumnoId = 1, acceptIncomplete = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await next.GetAsync("/api/planillas/historial/1")).StatusCode);
    }

    [Fact]
    public async Task Capture_GlobalBudgetAppliesAcrossStudents_AndFailedProviderConsumesBudget()
    {
        using var limited = _factory.WithWebHostBuilder(builder => builder.UseSetting("CaptureLimits:DailyRequestsGlobal", "1"));
        using var first = await AuthTestClient.ForSeededStudent(limited);
        _nlu.Guion("Prensa", null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await first.PostAsJsonAsync("/api/capturas/1/texto", new { texto = "Prensa" })).StatusCode);
        using var second = AuthTestClient.Anonymous(limited);
        await AuthTestClient.RefreshCsrf(second);
        var account = (await (await AuthTestClient.Register(limited, second, "Segundo", "second@example.test")).Content.ReadFromJsonAsync<WorkoutAgentic.Api.Features.Auth.AccountView>())!;
        (await second.PostAsJsonAsync("/api/auth/login", new { email = account.Email, password = AuthTestClient.Password })).EnsureSuccessStatusCode();
        await AuthTestClient.RefreshCsrf(second); await AuthTestClient.AcceptAgreement(second);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await second.PostAsJsonAsync($"/api/capturas/{account.StudentId}/texto", new { texto = "Prensa" })).StatusCode);
        Assert.Equal(1, _nlu.Consultas);
        using var scope = limited.Services.CreateScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<CapturasDbContext>().SesionesCaptura.CountAsync());
    }

    [Fact]
    public async Task Capture_ConcurrentReservations_DoNotExceedGlobalBudget()
    {
        using var limited = _factory.WithWebHostBuilder(builder => builder.UseSetting("CaptureLimits:DailyRequestsGlobal", "1"));
        using var client = AuthTestClient.Anonymous(limited);
        async Task<bool> Reserve(int id)
        {
            using var scope = limited.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<CaptureQuota>().TryReserveAsync(id, CancellationToken.None);
        }
        var reservations = await Task.WhenAll(Enumerable.Range(1, 8).Select(Reserve));
        Assert.Single(reservations, accepted => accepted);
        using var check = limited.Services.CreateScope();
        Assert.Equal(1, (await check.ServiceProvider.GetRequiredService<CapturasDbContext>().CaptureUsage.SingleAsync(u => u.Scope == "global")).Requests);
    }

    [Fact]
    public async Task Capture_PersonalQuotaRejection_DoesNotConsumeOtherStudentsGlobalBudget()
    {
        using var limited = _factory.WithWebHostBuilder(builder => builder.UseSetting("CaptureLimits:DailyRequestsPerStudent", "1"));
        using var client = AuthTestClient.Anonymous(limited);
        async Task<bool> Reserve(int id)
        {
            using var scope = limited.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<CaptureQuota>().TryReserveAsync(id, CancellationToken.None);
        }
        Assert.True(await Reserve(1)); Assert.False(await Reserve(1)); Assert.True(await Reserve(2));
        using var check = limited.Services.CreateScope();
        Assert.Equal(2, (await check.ServiceProvider.GetRequiredService<CapturasDbContext>().CaptureUsage.SingleAsync(u => u.Scope == "global")).Requests);
    }

    [Fact]
    public async Task Capture_MinuteLimit_IsPerAccountAndReturns429BeforeNlu()
    {
        using var limited = _factory.WithWebHostBuilder(builder => builder.UseSetting("CaptureLimits:RequestsPerMinute", "1"));
        using var client = await AuthTestClient.ForSeededStudent(limited);
        _nlu.Guion("Prensa", null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = "Prensa" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = "Prensa" })).StatusCode);
        Assert.Equal(1, _nlu.Consultas);
    }

    [Fact]
    public async Task Capture_WhileAnotherRequestIsRunning_DoesNotCallNluOrConsumeDailyBudget()
    {
        using var client = await Client();
        using var lease = _factory.Services.GetRequiredService<CaptureConcurrency>().TryAcquire(1);
        Assert.NotNull(lease);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = "Prensa" })).StatusCode);
        Assert.Equal(0, _nlu.Consultas);
        using var scope = _factory.Services.CreateScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<CapturasDbContext>().CaptureUsage.CountAsync());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Press inclinado con mancuernas", null)]
    [InlineData(null, 3)]
    public async Task CapturarTexto_ObservationsAfterCapture_ReturnsUpdatedGridWithCorrectTargets(string? exercise, int? ordinal)
    {
        // Synthetic NLU; HTTP authorization, session application and grid projection are real.
        using var client = await Client();
        foreach (var name in new[] { "Press inclinado con mancuernas", "Press de banca" })
        {
            var text = $"{name} cuatro series de doce con veinte kilos";
            var entities = new EntidadesNlu(name, null, 4, 12, 20, Unidad.Kg, null, null, null, null, name);
            _nlu.Guion(text, new(text, Clasif(IntentoCaptura.CargaEjercicio), entities, null));
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = text })).StatusCode);
        }
        const string note = "Sentí un leve tirón en el hombro derecho";
        var command = $"Observaciones {exercise}. {note}" + (ordinal is { } n ? $" en la serie {n}" : "");
        var observations = new EntidadesNlu(exercise, null, null, null, null, null, null, null, null, null,
            exercise, Observations: ordinal is null ? note : null,
            Series: ordinal is { } number ? [new(number, Observations: note)] : null);
        _nlu.Guion(command, new(command, Clasif(IntentoCaptura.CargaSerie), observations, null));

        var response = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = command });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rows = Deserialize(await response.Content.ReadAsStringAsync()).Respuesta.Sesion!.Filas!;
        Assert.Equal(8, rows.Count);
        var changed = rows.Where(row => row.Observations is not null).ToList();
        Assert.Equal(ordinal is null ? 4 : 1, changed.Count);
        Assert.All(changed, row =>
        {
            Assert.Equal(exercise ?? "Press de banca", row.EjercicioCanonico);
            Assert.Equal(note, row.Observations);
            if (ordinal is not null) Assert.Equal(ordinal, row.NroSerie);
        });
        Assert.All(rows, row => { Assert.Equal(12, row.Reps); Assert.Equal(20, row.PesoKg); });
    }

    // ─── Ayudas ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Capture_ObservationsOnEarlierExercise_ResolvesLastAndPreservesExistingNotesThroughConfirmation()
    {
        const string exercise = "Press de banca inclinado con mancuernas";
        const string drop = "Realicé un drop set con ocho repeticiones y 40 kilos por lado";
        using var client = await Client();
        foreach (var (name, count) in new[] { (exercise, 4), (exercise, 2), ("Remo", 2) })
        {
            var text = $"{name}, {count} series de doce con veinte kilos";
            var entities = new EntidadesNlu(name, null, count, 12, 20, Unidad.Kg, null, null, null, null, name);
            _nlu.Guion(text, new(text, Clasif(IntentoCaptura.CargaEjercicio), entities, null));
            (await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = text })).EnsureSuccessStatusCode();
        }
        var empty = new EntidadesNlu(null, null, null, null, null, null, null, null, null, null);
        var commands = new[]
        {
            ($"{exercise}, observaciones de la primera serie: nota anterior", empty with
                { EjercicioTexto = exercise, EjercicioNormalizado = exercise, SerieOrdinal = 1, Observations = "Nota anterior" }),
            ($"{exercise}, observaciones en la última serie: {drop}", empty with
                { EjercicioTexto = exercise, EjercicioNormalizado = exercise, TargetsLastSeries = true, Observations = drop }),
            ($"{exercise}, observaciones: buen control", empty with
                { EjercicioTexto = exercise, EjercicioNormalizado = exercise, Observations = "Buen control" }),
            ("Observaciones: control del remo", empty with { Observations = "Control del remo" }),
        };
        RespuestaCapturaTextoVista? captured = null;
        foreach (var (text, entities) in commands)
        {
            _nlu.Guion(text, new(text, Clasif(IntentoCaptura.CargaSerie), entities, null));
            var response = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = text });
            response.EnsureSuccessStatusCode();
            captured = Deserialize(await response.Content.ReadAsStringAsync());
        }
        var rows = captured!.Respuesta.Sesion!.Filas;
        Assert.Equal(8, rows.Count);
        Assert.Equal("Nota anterior", rows[0].Observations);
        Assert.All(rows.Skip(1).Take(4), row => Assert.Equal("Buen control", row.Observations));
        Assert.Equal(drop, rows[5].Observations);
        Assert.All(rows.Skip(6), row => Assert.Equal("Control del remo", row.Observations));
        Assert.All(rows, row => { Assert.Equal(12, row.Reps); Assert.Equal(20, row.PesoKg); });
        var repeated = commands[1];
        var noOp = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = repeated.Item1 });
        noOp.EnsureSuccessStatusCode();
        Assert.True(Deserialize(await noOp.Content.ReadAsStringAsync()).PreserveDraft);
        var confirmed = await client.PostAsJsonAsync("/api/planillas/confirmar", new { alumnoId = 1 });
        confirmed.EnsureSuccessStatusCode();
        var snapshot = await confirmed.Content.ReadFromJsonAsync<PlanillaConfirmadaVista>(JsonOptions);
        Assert.Equal(rows.Select(row => row.Observations), snapshot!.Filas.Select(row => row.Observations));
    }

    [Fact]
    public async Task Capture_ReportedSupinatedAndPronatedDictations_PreservesSeparateRowsAndSnapshot()
    {
        const string supinated = "Jalón al pecho con agarre supino";
        const string pronated = "Jalón al pecho con agarre prono";
        const string first = "jalón al pecho con agarre supino, cuatro series, doce repeticiones, primera serie aproximación, doce repeticiones con 20 kilogramos, segunda serie aproximación, diez repeticiones con 40 kilogramos, tercera serie efectiva, diez repeticiones con 20 kilogramos, cuarta serie efectiva, ocho repeticiones con 100 kilogramos";
        const string second = "jalón al pecho con agarre prono, dos series. Primera serie aproximación, diez repeticiones con 100 kilogramos. Segunda serie efectiva, doce repeticiones con 115 kilogramos";
        // NLU simulado deliberadamente defectuoso: pierde el agarre en ambos nombres normalizados.
        var common = new EntidadesNlu(supinated, null, 4, 12, null, Unidad.Kg, null, null, null, null, "Jalón al pecho",
            Series: [new(1, 12, 20, Comments: "aproximación"), new(2, 10, 40, Comments: "aproximación"),
                new(3, 10, 20, Comments: "efectiva"), new(4, 8, 100, Comments: "efectiva")]);
        _nlu.Guion(first, new(first, Clasif(IntentoCaptura.CargaEjercicio), common, null));
        _nlu.Guion(second, new(second, Clasif(IntentoCaptura.CargaEjercicio), common with
        {
            EjercicioTexto = pronated, CantidadSeries = 2, Reps = null,
            Series = [new(1, 10, 100, Comments: "aproximación"), new(2, 12, 115, Comments: "efectiva")],
        }, null));
        using var client = await Client();
        (await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = first })).EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = second });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = Deserialize(await response.Content.ReadAsStringAsync());
        var rows = body.Respuesta.Sesion!.Filas;
        Assert.Equal(new[] { supinated, pronated }, rows.Select(row => row.EjercicioCanonico).Distinct());
        Assert.Equal(new[] { 1, 2, 3, 4, 1, 2 }, rows.Select(row => row.NroSerie));
        Assert.Equal(new int?[] { 12, 10, 10, 8, 10, 12 }, rows.Select(row => row.Reps));
        Assert.Equal(new decimal?[] { 20, 40, 20, 100, 100, 115 }, rows.Select(row => row.PesoKg));
        var confirmed = await client.PostAsJsonAsync("/api/planillas/confirmar", new { alumnoId = 1 });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        var snapshot = await confirmed.Content.ReadFromJsonAsync<PlanillaConfirmadaVista>(JsonOptions);
        Assert.Equal(new[] { supinated, pronated }, snapshot!.Filas.Select(row => row.EjercicioCanonical).Distinct());
        Assert.Equal(new[] { 1, 2, 3, 4, 1, 2 }, snapshot.Filas.Select(row => row.NroSerie));
    }

    private Task<HttpClient> Client() => AuthTestClient.ForSeededStudent(_factory);

    private async Task<T> ConDbAsync<T>(Func<CapturasDbContext, Task<T>> read)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CapturasDbContext>();
        return await read(db);
    }

    private async Task<int> SesionesEnDbAsync() => await ConDbAsync(async db =>
        await db.SesionesCaptura.CountAsync());

    private async Task<int> SeedAlumnoAsync() => await ConDbAsync(async db =>
    {
        var alumno = new Alumno { Nombre = "Alumno de prueba" };
        db.Alumnos.Add(alumno);
        await db.SaveChangesAsync();
        return alumno.Id;
    });

    private async Task<(int AlumnoId, int EjercicioId, string Canonico)> SeedAlumnoConEjercicioAsync(
        string canonico) => await ConDbAsync(async db =>
    {
        var alumno = new Alumno { Nombre = "Alumno de prueba" };
        var ejercicio = new Ejercicio
        {
            NombreCanonico = canonico,
            Apodos = ["prensa"],
            GrupoMuscular = "pierna",
            UsaPeso = true,
        };
        db.Alumnos.Add(alumno);
        db.Ejercicios.Add(ejercicio);
        await db.SaveChangesAsync();
        return (alumno.Id, ejercicio.Id, canonico);
    });

    private async Task<int> SeedAlumnoConSesionExpiradaAsync() => await ConDbAsync(async db =>
    {
        var sesion = new SesionCaptura
        {
            Estado = EstadoSesionCaptura.Expirada,
            UltimaActividadUtc = DateTime.UtcNow.AddHours(-3),
        };
        db.Add(new Alumno { Nombre = "Alumno de prueba", Sesiones = [sesion] });
        await db.SaveChangesAsync();
        return sesion.AlumnoId;
    });

    private static RespuestaCapturaTextoVista Deserialize(string json) =>
        JsonSerializer.Deserialize<RespuestaCapturaTextoVista>(json, JsonOptions)
        ?? throw new InvalidOperationException("La respuesta no deserializa a RespuestaCapturaTextoVista.");

    // ─── Análisis sintéticos (mismas formas que SesionCapturaServicioTests) ────

    private static ClasificacionIntent Clasif(IntentoCaptura intento) => ClasificacionIntent.Ok(intento, 0.9);

    private static AnalisisCaptura AnalisisTexto(string texto, IntentoCaptura intento) =>
        new(texto, Clasif(intento), null, null);

    private static AnalisisCaptura AnalisisAlta(
        int ejercicioId, string canonico, string texto, int? cantidadSeries = null) =>
        new(
            texto,
            Clasif(IntentoCaptura.CargaEjercicio),
            new EntidadesNlu(
                EjercicioTexto: canonico, SerieOrdinal: null, CantidadSeries: cantidadSeries,
                Reps: null, PesoKg: null, Unidad: null, TiempoSegundos: null,
                DescansoSegundos: null, CampoAclarar: null, PreguntaAclarar: null),
            ResolucionEjercicio: ResultadoResolucionEjercicio.Matcheado(ejercicioId, canonico, 1.0));

    private static AnalisisCaptura AnalisisSeriesSinEjercicio(string texto) =>
        // Dictado fuera de la regla (ADR-0013): series SIN ejercicio nombrado.
        new(
            texto,
            Clasif(IntentoCaptura.CargaSerie),
            new EntidadesNlu(
                EjercicioTexto: null, SerieOrdinal: null, CantidadSeries: 3,
                Reps: 12, PesoKg: 60m, Unidad: Unidad.Kg, TiempoSegundos: null,
                DescansoSegundos: null, CampoAclarar: null, PreguntaAclarar: null),
            ResolucionEjercicio: null);

    // NLU sintético con guion texto → análisis (null = etapa fallida). Los
    // tests NO reimplementan NLU: las etapas reales tienen su propia suite.
    private sealed class NluDePrueba : IMensajesNlu
    {
        private readonly Dictionary<string, AnalisisCaptura?> _guion = new(StringComparer.Ordinal);

        public int Consultas { get; private set; }

        public void Guion(string texto, AnalisisCaptura? analisis) => _guion[texto] = analisis;

        public Task<AnalisisCaptura?> AnalizarTextoAsync(
            string texto, CancellationToken cancellationToken)
        {
            Consultas++;
            if (!_guion.TryGetValue(texto, out var analisis))
            {
                throw new InvalidOperationException($"El test no guionó el texto: '{texto}'.");
            }

            return Task.FromResult(analisis);
        }
    }
}
