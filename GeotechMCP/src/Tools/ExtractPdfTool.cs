using System.ComponentModel;
using System.Text.Json;
using GeotechMCP.Services;
using ModelContextProtocol.Server;

namespace GeotechMCP.Tools;

[McpServerToolType]
public sealed class ExtractPdfTool
{
    private readonly PdfExtractorService  _extractor;
    private readonly ExcelExportService   _excel;

    public ExtractPdfTool(PdfExtractorService extractor, ExcelExportService excel)
    {
        _extractor = extractor;
        _excel     = excel;
    }

    [McpServerTool(Name = "geotech_extract_pdf")]
    [Description(
        "Parses a geotechnical PDF report into structured in-memory data maps " +
        "(BH, CBR, ERT, LLT, POT, TP). Detects table types per page in parallel. " +
        "Optionally writes an Excel summary. " +
        "Call geotech://data-maps resource afterwards to read the extracted data.")]
    public string ExtractPdf(
        [Description("Absolute path to the geotechnical PDF report on the local filesystem.")]
        string pdfPath,

        [Description(
            "Where to save the extracted Excel summary. " +
            "Omit to skip Excel output. " +
            "Example: C:\\Reports\\Geotech_Extracted.xlsx")]
        string? outputExcelPath = null)
    {
        try
        {
            var result = _extractor.Extract(pdfPath);

            string? excelPath = null;
            if (!string.IsNullOrWhiteSpace(outputExcelPath) && result.TotalRows > 0)
            {
                // Build flat GeoTestDto list from extracted maps for Excel export
                var tests = BuildTestDtosFromMaps();
                if (tests.Count > 0)
                {
                    var exportResult = _excel.Export(tests, outputExcelPath);
                    excelPath = exportResult.Path;
                }
            }

            return JsonSerializer.Serialize(new
            {
                status         = "ok",
                tables_found   = result.TypesDetected.Length,
                rows_total     = result.TotalRows,
                types_detected = result.TypesDetected,
                excel_path     = excelPath,
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
        }
    }

    // Build minimal GeoTestDto list from extracted maps (for Excel export only).
    // Full placement is done by geotech_generate_tests.
    private List<Models.GeoTestDto> BuildTestDtosFromMaps()
    {
        var list = new List<Models.GeoTestDto>();

        void AddFromMap(
            Dictionary<string, Dictionary<string, string>> map,
            Models.TestType type)
        {
            foreach (var (id, attrs) in map)
            {
                double.TryParse(attrs.GetValueOrDefault("EASTING"),  out double x);
                double.TryParse(attrs.GetValueOrDefault("NORTHING"), out double y);
                double.TryParse(attrs.GetValueOrDefault("DEPTH"),    out double depth);

                list.Add(new Models.GeoTestDto
                {
                    Id         = id,
                    Type       = type,
                    X          = x,
                    Y          = y,
                    Depth      = depth,
                    ConfigCode = type.ToString(),
                });
            }
        }

        AddFromMap(_extractor.BhDataMap,  Models.TestType.BH);
        AddFromMap(_extractor.CbrDataMap, Models.TestType.CBR);
        AddFromMap(_extractor.ErtDataMap, Models.TestType.ERT);
        AddFromMap(_extractor.LltDataMap, Models.TestType.LLT);
        AddFromMap(_extractor.PotDataMap, Models.TestType.POT);
        AddFromMap(_extractor.TpDataMap,  Models.TestType.TP);

        return list;
    }
}
