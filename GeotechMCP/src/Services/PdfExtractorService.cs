using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using Microsoft.Extensions.Logging;

namespace GeotechMCP.Services;

/// <summary>
/// Parses a geotechnical PDF report into in-memory data maps.
/// Ported from <c>PdfTableExtractorMain.cs</c>.
///
/// Each data map key = test ID (e.g. "BH-1"), value = attribute dictionary.
/// </summary>
public sealed class PdfExtractorService
{
    private readonly ILogger<PdfExtractorService> _log;

    // ── In-memory data maps (populated after Extract()) ───
    public Dictionary<string, Dictionary<string, string>> BhDataMap  { get; } = [];
    public Dictionary<string, Dictionary<string, string>> CbrDataMap { get; } = [];
    public Dictionary<string, Dictionary<string, string>> ErtDataMap { get; } = [];
    public Dictionary<string, Dictionary<string, string>> LltDataMap { get; } = [];
    public Dictionary<string, Dictionary<string, string>> PotDataMap { get; } = [];
    public Dictionary<string, Dictionary<string, string>> TpDataMap  { get; } = [];

    // Convenience: all maps keyed by type code
    private Dictionary<string, Dictionary<string, Dictionary<string, string>>> AllMaps => new()
    {
        ["BH"]  = BhDataMap,
        ["CBR"] = CbrDataMap,
        ["ERT"] = ErtDataMap,
        ["LLT"] = LltDataMap,
        ["POT"] = PotDataMap,
        ["TP"]  = TpDataMap,
    };

    public PdfExtractorService(ILogger<PdfExtractorService> log) => _log = log;

    // ── Public API ────────────────────────────────────────

    public ExtractionResult Extract(string pdfPath)
    {
        if (!File.Exists(pdfPath))
            throw new FileNotFoundException($"PDF not found: {pdfPath}");

        // Clear previous run
        foreach (var m in AllMaps.Values) m.Clear();

        int totalRows = 0;
        var typesDetected = new HashSet<string>();

        using var reader = new PdfReader(pdfPath);
        using var doc    = new PdfDocument(reader);

        int pageCount = doc.GetNumberOfPages();
        _log.LogInformation("PDF has {Pages} pages", pageCount);

        // Process pages in parallel for speed (read-only, safe)
        var results = new (string TypeCode, List<Dictionary<string, string>> Rows)[pageCount];

        Parallel.For(0, pageCount, i =>
        {
            var page   = doc.GetPage(i + 1);
            var strat  = new SimpleTextExtractionStrategy();
            var text   = PdfTextExtractor.GetTextFromPage(page, strat);
            results[i] = DetectAndParseTable(text, i + 1);
        });

        // Merge results (serial — avoids concurrent dict writes)
        foreach (var (typeCode, rows) in results)
        {
            if (typeCode == "UNKNOWN" || rows.Count == 0) continue;

            var map = AllMaps[typeCode];
            typesDetected.Add(typeCode);

            foreach (var row in rows)
            {
                if (row.TryGetValue("ID", out var id) && !string.IsNullOrWhiteSpace(id))
                {
                    map[id] = row;
                    totalRows++;
                }
            }

            _log.LogInformation("Type {Type}: {Count} rows merged", typeCode, rows.Count);
        }

        return new ExtractionResult(totalRows, [.. typesDetected]);
    }

    public Dictionary<string, object> GetAllDataMaps()
    {
        var result = new Dictionary<string, object>();
        foreach (var (code, map) in AllMaps)
            result[code + "_DATA_MAP"] = map;
        return result;
    }

    // ── Page detection + parsing ──────────────────────────

    private static (string TypeCode, List<Dictionary<string, string>> Rows) DetectAndParseTable(
        string pageText, int pageNum)
    {
        string upper = pageText.ToUpper();

        string typeCode =
            upper.Contains("BOREHOLE") || upper.Contains("BH-")       ? "BH"  :
            upper.Contains("CBR") || upper.Contains("CALIFORNIA")      ? "CBR" :
            upper.Contains("ERT") || upper.Contains("RESISTIVITY")     ? "ERT" :
            upper.Contains("LLT") || upper.Contains("LOAD TEST")       ? "LLT" :
            upper.Contains("POT") || upper.Contains("PLATE")           ? "POT" :
            upper.Contains("TP-") || upper.Contains("TRIAL PIT")       ? "TP"  :
            "UNKNOWN";

        if (typeCode == "UNKNOWN")
            return ("UNKNOWN", []);

        var rows = typeCode switch
        {
            "BH"  => ParseBhTable(pageText),
            "CBR" => ParseCbrTable(pageText),
            "ERT" => ParseErtTable(pageText),
            "LLT" => ParseGenericTable(pageText, "LLT"),
            "POT" => ParseGenericTable(pageText, "POT"),
            "TP"  => ParseGenericTable(pageText, "TP"),
            _     => new List<Dictionary<string, string>>()
        };

        return (typeCode, rows);
    }

    // ── Type-specific parsers ─────────────────────────────
    // Each parser extracts rows from the raw page text.
    // Regex patterns are tuned to common geotechnical report formats.
    // Adjust these patterns to match your specific PDF layout.

    private static List<Dictionary<string, string>> ParseBhTable(string text)
    {
        var rows = new List<Dictionary<string, string>>();
        // Pattern: BH-N  <easting>  <northing>  <depth>
        var matches = System.Text.RegularExpressions.Regex.Matches(
            text,
            @"(BH-\d+)\s+([\d.]+)\s+([\d.]+)\s+([\d.]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            rows.Add(new Dictionary<string, string>
            {
                ["ID"]       = m.Groups[1].Value.ToUpper(),
                ["EASTING"]  = m.Groups[2].Value,
                ["NORTHING"] = m.Groups[3].Value,
                ["DEPTH"]    = m.Groups[4].Value,
            });
        }
        return rows;
    }

    private static List<Dictionary<string, string>> ParseCbrTable(string text)
    {
        var rows = new List<Dictionary<string, string>>();
        var matches = System.Text.RegularExpressions.Regex.Matches(
            text,
            @"(CBR-\d+)\s+([\d.]+)\s+([\d.]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            rows.Add(new Dictionary<string, string>
            {
                ["ID"]       = m.Groups[1].Value.ToUpper(),
                ["EASTING"]  = m.Groups[2].Value,
                ["NORTHING"] = m.Groups[3].Value,
            });
        }
        return rows;
    }

    private static List<Dictionary<string, string>> ParseErtTable(string text)
    {
        var rows = new List<Dictionary<string, string>>();
        var matches = System.Text.RegularExpressions.Regex.Matches(
            text,
            @"(ERT-\d+)\s+([\d.]+)\s+([\d.]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            rows.Add(new Dictionary<string, string>
            {
                ["ID"]       = m.Groups[1].Value.ToUpper(),
                ["EASTING"]  = m.Groups[2].Value,
                ["NORTHING"] = m.Groups[3].Value,
            });
        }
        return rows;
    }

    private static List<Dictionary<string, string>> ParseGenericTable(string text, string prefix)
    {
        var rows = new List<Dictionary<string, string>>();
        var matches = System.Text.RegularExpressions.Regex.Matches(
            text,
            $@"({prefix}-\d+)\s+([\d.]+)\s+([\d.]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            rows.Add(new Dictionary<string, string>
            {
                ["ID"]       = m.Groups[1].Value.ToUpper(),
                ["EASTING"]  = m.Groups[2].Value,
                ["NORTHING"] = m.Groups[3].Value,
            });
        }
        return rows;
    }
}

public record ExtractionResult(int TotalRows, string[] TypesDetected);
