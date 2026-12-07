using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace WorkoutAgentic.Api.Features.Routines;

// Only reads document XML; never evaluates formulas, macros, external links or HTML.
internal static class OfficeRoutineReader
{
    private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static double Number(string? value, double fallback) => double.TryParse(value, NumberStyles.Float,
        CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : fallback;
    private static int Integer(string? value, int fallback = 0) => int.TryParse(value, out var n) ? n : fallback;

    internal static RoutineLayout Read(byte[] bytes, string extension)
    {
        using var stream = new MemoryStream(bytes);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        if (zip.Entries.Count > 3000 || zip.Entries.Sum(e => e.Length) > 30 * 1024 * 1024)
            throw new RoutineImportException("El documento descomprimido es demasiado grande.");
        return extension == ".xlsx" ? Spreadsheet(zip) : Word(zip);
    }

    private static XDocument? Xml(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path);
        if (entry is null) return null;
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 20 * 1024 * 1024 });
        return XDocument.Load(reader);
    }

    private static RoutineLayout Spreadsheet(ZipArchive zip)
    {
        var workbook = Xml(zip, "xl/workbook.xml") ?? throw new RoutineImportException("No es un archivo Excel .xlsx válido.");
        var rels = Xml(zip, "xl/_rels/workbook.xml.rels")?.Root?.Elements()
            .Where(e => (string?)e.Attribute("TargetMode") != "External")
            .ToDictionary(e => (string)e.Attribute("Id")!, e => (string)e.Attribute("Target")!) ?? [];
        var strings = Xml(zip, "xl/sharedStrings.xml")?.Descendants(S + "si")
            .Select(e => string.Concat(e.Descendants(S + "t").Select(t => t.Value))).ToArray() ?? [];
        var styles = Xml(zip, "xl/styles.xml");
        var theme = Xml(zip, "xl/theme/theme1.xml");
        var date1904 = (string?)workbook.Root?.Element(S + "workbookPr")?.Attribute("date1904") is "1" or "true";
        var warnings = new List<string>();
        if (zip.Entries.Any(e => e.FullName.StartsWith("xl/drawings/")))
            warnings.Add("Las imágenes, logos y gráficos del Excel se consultan en el original; no se reproducen en la grilla.");
        if (workbook.Descendants(S + "sheet").Any(e => (string?)e.Attribute("state") is "hidden" or "veryHidden"))
            warnings.Add("Se incluyen también las pestañas ocultas del archivo original.");
        var sheets = new List<RoutineSheet>();
        foreach (var definition in workbook.Descendants(S + "sheet"))
        {
            var relationship = (string?)definition.Attribute(R + "id") ?? "";
            if (!rels.TryGetValue(relationship, out var target)) throw new RoutineImportException("Falta una pestaña del archivo Excel.");
            var path = new Uri(new Uri("https://document.invalid/xl/workbook.xml"), target).AbsolutePath.TrimStart('/');
            if (!path.StartsWith("xl/", StringComparison.Ordinal)) throw new RoutineImportException("La referencia de una pestaña no es válida.");
            var xml = Xml(zip, path) ?? throw new RoutineImportException("No pudimos leer una pestaña del Excel.");
            var sheetId = $"s{sheets.Count}";
            var all = xml.Descendants(S + "sheetData").Descendants(S + "c").ToList();
            var valued = all.Where(c => c.Element(S + "v") is not null || c.Element(S + "is") is not null || c.Element(S + "f") is not null).ToList();
            if (valued.Count == 0) continue;
            var merges = xml.Descendants(S + "mergeCell").Select(m => Range((string?)m.Attribute("ref") ?? "")).ToList();
            var maxRow = Math.Max(valued.Max(c => Position((string?)c.Attribute("r") ?? "").Row), merges.Count > 0 ? merges.Max(m => m.End.Row) : 0);
            var maxCol = Math.Max(valued.Max(c => Position((string?)c.Attribute("r") ?? "").Column), merges.Count > 0 ? merges.Max(m => m.End.Column) : 0);
            if (maxRow >= 1500 || maxCol >= 60 || sheets.Count >= 20)
                throw new RoutineImportException("El Excel supera el límite de 20 pestañas, 1500 filas o 60 columnas por pestaña.");
            var defaultWidth = Number((string?)xml.Root?.Element(S + "sheetFormatPr")?.Attribute("defaultColWidth"), 12) * 7 + 5;
            var widths = Enumerable.Repeat(Math.Clamp(defaultWidth, 20, 800), maxCol + 1).ToList();
            foreach (var col in xml.Descendants(S + "col"))
                for (var i = Math.Max(0, Integer((string?)col.Attribute("min"), 1) - 1); i < Math.Min(widths.Count, Integer((string?)col.Attribute("max"), 1)); i++)
                    widths[i] = Math.Clamp(Number((string?)col.Attribute("width"), 12) * 7 + 5, 20, 800);
            var heights = Enumerable.Repeat(24d, maxRow + 1).ToList();
            foreach (var row in xml.Descendants(S + "row"))
            {
                var index = Integer((string?)row.Attribute("r"), 1) - 1;
                if (index >= 0 && index < heights.Count) heights[index] = Math.Clamp(Number((string?)row.Attribute("ht"), 18) * 4 / 3, 16, 600);
            }
            var cells = new List<RoutineCell>();
            foreach (var cell in all)
            {
                var pos = Position((string?)cell.Attribute("r") ?? "");
                if (pos.Row > maxRow || pos.Column > maxCol) continue;
                var merge = merges.FirstOrDefault(m => m.Start.Row <= pos.Row && pos.Row <= m.End.Row
                    && m.Start.Column <= pos.Column && pos.Column <= m.End.Column);
                if (merge != default && merge.Start != pos) continue;
                var type = (string?)cell.Attribute("t");
                var raw = cell.Element(S + "v")?.Value ?? "";
                var text = type switch
                {
                    "s" => int.TryParse(raw, out var i) && i >= 0 && i < strings.Length ? strings[i] : "",
                    "inlineStr" => string.Concat(cell.Descendants(S + "t").Select(t => t.Value)),
                    "b" => raw == "1" ? "TRUE" : "FALSE",
                    _ => raw,
                };
                if (cell.Element(S + "f") is not null && raw.Length == 0)
                    warnings.Add("Hay fórmulas sin resultado guardado. Abrí y guardá el Excel para conservar sus valores; no se calculan al importar.");
                var styleIndex = Integer((string?)cell.Attribute("s"));
                if (type is null or "n") text = NumberText(raw, styles, styleIndex, date1904);
                var style = ExcelStyle(styles, theme, styleIndex);
                cells.Add(new RoutineCell($"{sheetId}-{pos.Row}-{pos.Column}", pos.Row, pos.Column,
                    merge == default ? 1 : merge.End.Row - pos.Row + 1,
                    merge == default ? 1 : merge.End.Column - pos.Column + 1, text, style));
            }
            sheets.Add(new RoutineSheet(sheetId, (string?)definition.Attribute("name") ?? "Hoja", widths, heights, cells));
        }
        warnings.Add("Se conservan los valores guardados de las celdas. Los formatos numéricos especiales y condicionales pueden diferir del original.");
        return new RoutineLayout(sheets, warnings.Distinct().ToList());
    }

    private static string NumberText(string raw, XDocument? styles, int styleIndex, bool date1904)
    {
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value)) return raw;
        var xf = styles?.Root?.Element(S + "cellXfs")?.Elements().ElementAtOrDefault(styleIndex);
        var formatId = Integer((string?)xf?.Attribute("numFmtId"));
        var code = (string?)styles?.Root?.Element(S + "numFmts")?.Elements(S + "numFmt")
            .FirstOrDefault(f => Integer((string?)f.Attribute("numFmtId")) == formatId)?.Attribute("formatCode");
        code ??= formatId switch { 1 => "0", 2 => "0.00", 9 => "0%", 10 => "0.00%", _ => null };
        if (formatId is >= 14 and <= 22 && value is >= 0 and < 2950000)
        {
            var date = DateTime.FromOADate(value + (date1904 ? 1462 : 0));
            return date.ToString(formatId is >= 18 and <= 21 ? "HH:mm:ss" : formatId == 22 ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy", CultureInfo.InvariantCulture);
        }
        // Only known numeric masks; unsupported locale/accounting masks keep the saved value.
        if (code is not null && System.Text.RegularExpressions.Regex.IsMatch(code, "^0(?:\\.0{1,6})?%?$"))
            return (code.EndsWith('%') ? value * 100 : value).ToString(code.TrimEnd('%'), CultureInfo.InvariantCulture)
                + (code.EndsWith('%') ? "%" : "");
        return raw;
    }

    private static RoutineCellStyle ExcelStyle(XDocument? styles, XDocument? theme, int index)
    {
        var xf = styles?.Root?.Element(S + "cellXfs")?.Elements().ElementAtOrDefault(index);
        XElement? Item(string group, string attribute) => styles?.Root?.Element(S + group)?.Elements()
            .ElementAtOrDefault(Integer((string?)xf?.Attribute(attribute)));
        var font = Item("fonts", "fontId");
        var fill = Item("fills", "fillId");
        var border = Item("borders", "borderId");
        string? Edge(string side) => border?.Element(S + side)?.Attribute("style") is null ? null
            : Color(border.Element(S + side)?.Element(S + "color"), theme) ?? "#999999";
        var alignment = (string?)xf?.Element(S + "alignment")?.Attribute("horizontal");
        var fontName = (string?)font?.Element(S + "name")?.Attribute("val");
        // Do not propagate arbitrary CSS from an untrusted document.
        if (fontName is not null && !System.Text.RegularExpressions.Regex.IsMatch(fontName, "^[a-zA-Z0-9 ,_-]{1,80}$")) fontName = null;
        return new RoutineCellStyle(Color(fill?.Element(S + "patternFill")?.Element(S + "fgColor"), theme),
            Color(font?.Element(S + "color"), theme), font?.Element(S + "b") is { } bold && (string?)bold.Attribute("val") != "0",
            font?.Element(S + "i") is { } italic && (string?)italic.Attribute("val") != "0",
            Math.Clamp(Number((string?)font?.Element(S + "sz")?.Attribute("val"), 10.5) * 4 / 3, 8, 48),
            alignment is "center" or "right" ? alignment : "left", fontName, Edge("top"), Edge("right"), Edge("bottom"), Edge("left"));
    }

    private static string? Color(XElement? element, XDocument? theme = null)
    {
        var value = (string?)element?.Attribute("rgb");
        if (value is { Length: 8 }) value = value[2..];
        if (value is not { Length: 6 } || !value.All(Uri.IsHexDigit))
        {
            var themeIndex = Integer((string?)element?.Attribute("theme"), -1);
            string[] themeNames = ["lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];
            var themeColor = themeIndex >= 0 && themeIndex < themeNames.Length
                ? theme?.Descendants().FirstOrDefault(e => e.Name.LocalName == "clrScheme")?.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == themeNames[themeIndex])?.Elements().FirstOrDefault() : null;
            value = (string?)themeColor?.Attribute("val") ?? (string?)themeColor?.Attribute("lastClr");
            if (themeColor?.Name.LocalName == "sysClr") value = (string?)themeColor.Attribute("lastClr");
        }
        if (value is { Length: 6 } && value.All(Uri.IsHexDigit))
        {
            var tint = Math.Clamp(Number((string?)element?.Attribute("tint"), 0), -1, 1);
            if (tint != 0)
            {
                var channels = Enumerable.Range(0, 3).Select(i => Convert.ToInt32(value.Substring(i * 2, 2), 16));
                return "#" + string.Concat(channels.Select(c => ((int)Math.Round(tint < 0 ? c * (1 + tint) : c * (1 - tint) + 255 * tint)).ToString("X2")));
            }
            return "#" + value;
        }
        return (string?)element?.Attribute("indexed") switch { "0" or "8" => "#000000", "1" or "9" => "#FFFFFF", _ => null };
    }

    private static (int Row, int Column) Position(string reference)
    {
        var column = 0;
        var digits = "";
        foreach (var c in reference.Replace("$", ""))
            if (c is >= 'A' and <= 'Z') column = checked(column * 26 + c - 'A' + 1);
            else if (char.IsDigit(c)) digits += c;
        if (column < 1 || !int.TryParse(digits, out var row) || row < 1)
            throw new RoutineImportException("Una referencia de celda no es válida.");
        return (row - 1, column - 1);
    }

    private static ((int Row, int Column) Start, (int Row, int Column) End) Range(string value)
    {
        var parts = value.Split(':');
        var start = Position(parts[0]);
        var end = parts.Length == 2 ? Position(parts[1]) : start;
        if (end.Row < start.Row || end.Column < start.Column) throw new RoutineImportException("Una combinación de celdas no es válida.");
        return (start, end);
    }

    private static RoutineLayout Word(ZipArchive zip)
    {
        var document = Xml(zip, "word/document.xml") ?? throw new RoutineImportException("No es un archivo Word .docx válido.");
        var sheets = new List<RoutineSheet>();
        var block = 0;
        foreach (var element in document.Root?.Element(W + "body")?.Elements() ?? [])
        {
            if (element.Name != W + "tbl" && element.Name != W + "p") continue;
            var id = $"s{block++}";
            if (element.Name == W + "p")
            {
                var text = WordText(element);
                if (!string.IsNullOrWhiteSpace(text)) sheets.Add(new RoutineSheet(id, $"Texto {block}", [700], [32],
                    [new RoutineCell(id + "-0-0", 0, 0, 1, 1, text, new RoutineCellStyle())]));
                continue;
            }
            var grid = element.Element(W + "tblGrid")?.Elements(W + "gridCol").Select(c =>
                Math.Clamp(Number((string?)c.Attribute(W + "w"), 1800) / 15, 20, 800)).ToList() ?? [];
            var rows = element.Elements(W + "tr").ToList();
            if (grid.Count == 0) grid = Enumerable.Repeat(140d, rows.Max(r => r.Elements(W + "tc").Count())).ToList();
            var cells = new List<RoutineCell>();
            for (var row = 0; row < rows.Count; row++)
            {
                var col = Integer((string?)rows[row].Element(W + "trPr")?.Element(W + "gridBefore")?.Attribute(W + "val"));
                foreach (var cell in rows[row].Elements(W + "tc"))
                {
                    var span = Integer((string?)cell.Element(W + "tcPr")?.Element(W + "gridSpan")?.Attribute(W + "val"), 1);
                    var vertical = cell.Element(W + "tcPr")?.Element(W + "vMerge");
                    if (vertical is not null && (string?)vertical.Attribute(W + "val") != "restart")
                    {
                        var above = cells.FindLastIndex(c => c.Column == col && c.ColumnSpan == span && c.Row + c.RowSpan == row);
                        if (above < 0) throw new RoutineImportException("Una combinación vertical de Word no se pudo reconocer.");
                        cells[above] = cells[above] with { RowSpan = cells[above].RowSpan + 1 };
                    }
                    else
                    {
                        var run = cell.Descendants(W + "rPr").FirstOrDefault();
                        var background = (string?)cell.Element(W + "tcPr")?.Element(W + "shd")?.Attribute(W + "fill");
                        var color = (string?)run?.Element(W + "color")?.Attribute(W + "val");
                        string? Hex(string? v) => v is { Length: 6 } && v.All(Uri.IsHexDigit) ? "#" + v : null;
                        var align = (string?)cell.Descendants(W + "jc").FirstOrDefault()?.Attribute(W + "val");
                        cells.Add(new RoutineCell($"{id}-{row}-{col}", row, col, 1, span, WordText(cell),
                            new RoutineCellStyle(Hex(background), Hex(color), run?.Element(W + "b") is not null,
                                run?.Element(W + "i") is not null, Math.Clamp(Number((string?)run?.Element(W + "sz")?.Attribute(W + "val"), 21) * 2 / 3, 8, 48),
                                align is "center" or "right" ? align : "left")));
                    }
                    col += span;
                }
            }
            sheets.Add(new RoutineSheet(id, $"Tabla {block}", grid, rows.Select(r =>
                Math.Clamp(Number((string?)r.Element(W + "trPr")?.Element(W + "trHeight")?.Attribute(W + "val"), 420) / 15, 24, 600)).ToList(), cells));
        }
        return new RoutineLayout(sheets, ["Word: se conservan bloques y tablas. Fuentes, imágenes, bordes y estilos heredados pueden diferir; compará la vista previa con el original."]);
    }

    private static string WordText(XElement element) => string.Join("\n", (element.Name == W + "p" ? new[] { element } : element.Descendants(W + "p"))
        .Select(p => string.Concat(p.Descendants().Where(e => e.Name == W + "t" || e.Name == W + "br" || e.Name == W + "tab")
            .Select(e => e.Name == W + "br" ? "\n" : e.Name == W + "tab" ? "\t" : e.Value))));
}
