using System.Text.RegularExpressions;

namespace WorkoutAgentic.Api.Features.Routines;

internal sealed partial class DriveRoutineSource(IHttpClientFactory clients)
{
    internal static Uri Resolve(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https"
            || !uri.IsDefaultPort || uri.UserInfo.Length > 0 || uri.Host is not ("docs.google.com" or "drive.google.com"))
            throw new RoutineImportException("Pegá un enlace HTTPS de Google Sheets, Google Docs o un archivo de Google Drive.", 400);
        var match = DocumentPath().Match(uri.AbsolutePath);
        if (match.Success)
        {
            var kind = match.Groups[1].Value;
            var id = match.Groups[2].Value;
            return new Uri($"https://docs.google.com/{kind}/d/{id}/export?format={(kind == "spreadsheets" ? "xlsx" : "docx")}");
        }
        match = FilePath().Match(uri.AbsolutePath);
        var fileId = match.Success ? match.Groups[1].Value : Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query).GetValueOrDefault("id").ToString();
        if (!FileId().IsMatch(fileId)) throw new RoutineImportException("El enlace no identifica una planilla o un documento de Drive.", 400);
        return new Uri($"https://drive.usercontent.google.com/download?id={fileId}&export=download");
    }

    internal static bool AllowedDownload(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0
        && (uri.Host is "docs.google.com" or "drive.google.com" or "drive.usercontent.google.com"
            || uri.Host.EndsWith(".googleusercontent.com", StringComparison.Ordinal));

    public async Task<(byte[] Bytes, string Name)> ReadAsync(string? url, CancellationToken ct)
    {
        var uri = Resolve(url);
        var client = clients.CreateClient("routine-drive");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (!AllowedDownload(uri)) throw Unavailable();
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                continue;
            }
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType == "text/html") throw Unavailable();
            if (response.Content.Headers.ContentLength > RoutineFormat.MaxBytes)
                throw new RoutineImportException("El archivo supera el límite de 10 MB.", 413);
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            var bytes = await ReadLimitedAsync(input, ct);
            var supplied = response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"');
            return (bytes, Path.GetFileName(supplied ?? "Rutina de Drive"));
        }
        throw Unavailable();
    }

    internal static async Task<byte[]> ReadLimitedAsync(Stream input, CancellationToken ct)
    {
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            if (output.Length + read > RoutineFormat.MaxBytes) throw new RoutineImportException("El archivo supera el límite de 10 MB.", 413);
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private static RoutineImportException Unavailable() => new("No pudimos descargar el archivo. El enlace debe permitir acceso sin iniciar sesión. También podés descargarlo y cargarlo desde tu dispositivo.");
    [GeneratedRegex("^/(spreadsheets|document)/d/([A-Za-z0-9_-]{10,150})(?:/|$)")]
    private static partial Regex DocumentPath();
    [GeneratedRegex("^/file/d/([A-Za-z0-9_-]{10,150})(?:/|$)")]
    private static partial Regex FilePath();
    [GeneratedRegex("^[A-Za-z0-9_-]{10,150}$")]
    private static partial Regex FileId();
}
