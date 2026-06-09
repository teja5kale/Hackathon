using ClosedXML.Excel;
using GeotechMCP.Models;
using Microsoft.Extensions.Logging;

namespace GeotechMCP.Services;

/// <summary>
/// Exports GeoTest data to .xlsx.
/// One worksheet per test type: columns MARKED | EASTING | NORTHING.
/// Replaces the Microsoft.Office.Interop.Excel dependency in the original plugin.
/// </summary>
public sealed class ExcelExportService
{
    private readonly ILogger<ExcelExportService> _log;

    public ExcelExportService(ILogger<ExcelExportService> log) => _log = log;

    public ExportResult Export(List<GeoTestDto> tests, string outputPath)
    {
        var grouped = tests.GroupBy(t => t.ConfigCode).ToList();

        using var wb = new XLWorkbook();

        foreach (var group in grouped)
        {
            var ws = wb.AddWorksheet(SanitizeSheetName(group.Key));

            // Header row
            ws.Cell(1, 1).Value = "MARKED";
            ws.Cell(1, 2).Value = "EASTING";
            ws.Cell(1, 3).Value = "NORTHING";

            var headerRange = ws.Range(1, 1, 1, 3);
            headerRange.Style.Font.Bold        = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#0E7C86");
            headerRange.Style.Font.FontColor   = XLColor.White;

            int row = 2;
            foreach (var t in group.OrderBy(x => x.Id))
            {
                ws.Cell(row, 1).Value = t.Id;
                ws.Cell(row, 2).Value = Math.Round(t.X, 3);
                ws.Cell(row, 3).Value = Math.Round(t.Y, 3);
                row++;
            }

            ws.Columns().AdjustToContents();

            _log.LogInformation("Sheet '{Sheet}': {Rows} rows", group.Key, row - 2);
        }

        // Ensure directory exists
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        wb.SaveAs(outputPath);
        _log.LogInformation("Excel saved: {Path}", outputPath);

        return new ExportResult(outputPath, grouped.Count, tests.Count);
    }

    private static string SanitizeSheetName(string name)
    {
        // Excel sheet names: max 31 chars, no [ ] : * ? / \
        var invalid = new[] { '[', ']', ':', '*', '?', '/', '\\' };
        foreach (var c in invalid) name = name.Replace(c, '_');
        return name.Length > 31 ? name[..31] : name;
    }
}

public record ExportResult(string Path, int Sheets, int TotalRows);
