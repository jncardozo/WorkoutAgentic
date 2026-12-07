using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using WorkoutAgentic.Api.Features.Nlu;
using WorkoutAgentic.Api.Features.Routines;

namespace WorkoutAgentic.Api.Tests.Features.Routines;

public sealed class PdfRoutineReaderTests
{
    private sealed class Handler(string json, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? RequestBody { get; private set; }
        public string? RequestPath { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(ct);
            RequestPath = request.RequestUri!.AbsolutePath;
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
    private sealed class Clients(HttpClient client) : IHttpClientFactory { public HttpClient CreateClient(string name) => client; }
    private static PdfRoutineReader Reader(Handler handler) => new(new Clients(new HttpClient(handler)),
        Options.Create(new GeminiOptions { ApiKey = "test-key", BaseUrl = "https://provider.test", ModeloNlu = "test-nlu-model" }),
        Options.Create(new RoutineImportOptions()));

    private static PdfDocumentGrid ExampleDocument() => new([
        new("Rutina", [80, 220, 140], [
            new(30, [new("Día", 1, false, new()), new("Ejercicio", 1, false, new()), new("Series", 1, false, new())]),
            new(28, [new("Día 1", 1, false, new()), new("Press inclinado", 1, false, new()), new("3 x 8 · RIR 2", 1, false, new())]),
            new(28, [new("", 1, true, new()), new("Press inclinado", 1, false, new()), new("Back off", 1, false, new())]),
        ])], []);

    [Fact]
    public async Task Pdf_CompleteResponse_ValidatesTypedGridAndKeepsLiteralContent()
    {
        var layout = ExampleDocument();
        var json = JsonSerializer.Serialize(new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = JsonSerializer.Serialize(layout, RoutineFormat.Json) } } } } } });
        using var handler = new Handler(json);
        var result = await Reader(handler).ReadAsync("%PDF-fixture"u8.ToArray(), default);
        Assert.Equal("3 x 8 · RIR 2", result.Sheets[0].Cells.Single(c => c.Id == "p0-r1-c2").Text);
        Assert.Equal(2, result.Sheets[0].Cells.Single(c => c.Id == "p0-r1-c0").RowSpan);
        Assert.Equal(3, result.Sheets[0].RowHeights.Count);
        Assert.Equal(2, result.Sheets[0].Cells.Count(c => c.Text == "Press inclinado"));
        Assert.NotEmpty(result.Warnings);
        using var body = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal("application/pdf", body.RootElement.GetProperty("contents")[0].GetProperty("parts")[1].GetProperty("inline_data").GetProperty("mime_type").GetString());
        Assert.Equal(32768, body.RootElement.GetProperty("generationConfig").GetProperty("maxOutputTokens").GetInt32());
        Assert.Equal("minimal", body.RootElement.GetProperty("generationConfig").GetProperty("thinkingConfig").GetProperty("thinkingLevel").GetString());
        Assert.Equal("/models/gemini-3-flash-preview:generateContent", handler.RequestPath);
    }

    [Theory]
    [InlineData("MAX_TOKENS")]
    [InlineData("SAFETY")]
    public async Task Pdf_IncompleteResponse_RejectsEvenIfJsonLooksValid(string reason)
    {
        var json = JsonSerializer.Serialize(new { candidates = new[] { new { finishReason = reason, content = new { parts = new[] { new { text = JsonSerializer.Serialize(ExampleDocument(), RoutineFormat.Json) } } } } } });
        using var handler = new Handler(json);
        var error = await Assert.ThrowsAsync<RoutineImportException>(() => Reader(handler).ReadAsync("%PDF-fixture"u8.ToArray(), default));
        Assert.Equal(503, error.Status);
    }

    [Fact]
    public async Task Pdf_ProviderUnavailable_DoesNotReturnAnEmptyOrInventedGrid()
    {
        using var handler = new Handler("{}", HttpStatusCode.TooManyRequests);
        await Assert.ThrowsAsync<RoutineImportException>(() => Reader(handler).ReadAsync("%PDF-fixture"u8.ToArray(), default));
    }

    [Fact]
    public void Pdf_MergedFinalRows_DerivesDimensionsFromAllDeclaredRows()
    {
        var document = ExampleDocument();
        document.Sheets![0].Rows!.Add(new PdfRow(28, [new("", 1, true, new()), new("Face Pulls", 1, false, new()), new("2 x 10-12 RM", 1, false, new())]));
        var layout = PdfRoutineReader.BuildLayout(document);
        Assert.Equal(4, layout.Sheets[0].RowHeights.Count);
        Assert.Equal(3, layout.Sheets[0].Cells.Single(c => c.Text == "Día 1").RowSpan);
        Assert.Contains(layout.Sheets[0].Cells, c => c.Text == "Face Pulls" && c.Row == 3);
    }

    [Fact]
    public void Pdf_OrphanOrPartialMerge_RejectsWithoutMovingCellsOrDiscardingText()
    {
        var document = ExampleDocument();
        document.Sheets![0].Rows![0].Cells![0] = new PdfCell("", 1, true, new());
        Assert.Throws<RoutineImportException>(() => PdfRoutineReader.BuildLayout(document));
        document = ExampleDocument();
        document.Sheets![0].Rows![2].Cells![0] = new PdfCell("Texto que no se puede perder", 1, true, new());
        Assert.Throws<RoutineImportException>(() => PdfRoutineReader.BuildLayout(document));
        document = ExampleDocument();
        document.Sheets![0].Rows![2].Cells!.RemoveAt(2);
        Assert.Throws<RoutineImportException>(() => PdfRoutineReader.BuildLayout(document));
    }
}
