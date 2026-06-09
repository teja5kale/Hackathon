// ─── DrawTestsTool ────────────────────────────────────────
using System.ComponentModel;
using System.Text.Json;
using GeotechMCP.Models;
using GeotechMCP.Services;
using ModelContextProtocol.Server;

namespace GeotechMCP.Tools;

[McpServerToolType]
public sealed class DrawTestsTool
{
    private readonly AcadBridgeService _acad;
    private const string LAYER = "GEOTECH_TESTS";

    public DrawTestsTool(AcadBridgeService acad) => _acad = acad;

    [McpServerTool(Name = "geotech_draw_tests")]
    [Description(
        "Draws GeoTest objects in the active AutoCAD drawing as circles + labels " +
        "on the GEOTECH_TESTS layer. Accepts the JSON array output of geotech_generate_tests.")]
    public string DrawTests(
        [Description("JSON array of GeoTestDto objects (output of geotech_generate_tests).")]
        string testsJson)
    {
        List<GeoTestDto> tests;
        try
        {
            tests = JsonSerializer.Deserialize<List<GeoTestDto>>(testsJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = $"Invalid testsJson: {ex.Message}" });
        }

        if (tests.Count == 0)
            return JsonSerializer.Serialize(new { status = "error", message = "tests array is empty." });

        try
        {
            _acad.EnsureLayer(LAYER);

            int drawn = 0, skipped = 0;
            foreach (var t in tests)
            {
                try
                {
                    _acad.AddCircle(t.X, t.Y, 2.5, LAYER);            // symbol circle r=2.5m
                    _acad.AddText(t.Id, t.X + 3, t.Y + 1, 2.0, LAYER); // ID label offset
                    drawn++;
                }
                catch { skipped++; }
            }

            return JsonSerializer.Serialize(new { status = "ok", drawn, skipped });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
        }
    }
}


// ─── ExportExcelTool ──────────────────────────────────────
[McpServerToolType]
public sealed class ExportExcelTool
{
    private readonly ExcelExportService _excel;

    public ExportExcelTool(ExcelExportService excel) => _excel = excel;

    [McpServerTool(Name = "geotech_export_excel")]
    [Description(
        "Exports GeoTest coordinate data to .xlsx. " +
        "One sheet per test type with columns MARKED | EASTING | NORTHING.")]
    public string ExportExcel(
        [Description("JSON array of GeoTestDto objects.")]
        string testsJson,

        [Description("Output .xlsx file path. Default: Desktop\\GeotechTests.xlsx")]
        string? outputPath = null)
    {
        List<GeoTestDto> tests;
        try
        {
            tests = JsonSerializer.Deserialize<List<GeoTestDto>>(testsJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = $"Invalid testsJson: {ex.Message}" });
        }

        try
        {
            var path = outputPath
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "GeotechTests.xlsx");

            var result = _excel.Export(tests, path);
            return JsonSerializer.Serialize(new
            {
                status     = "ok",
                path       = result.Path,
                sheets     = result.Sheets,
                rows_total = result.TotalRows,
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
        }
    }
}


// ─── PlaceTablesTool ─────────────────────────────────────
[McpServerToolType]
public sealed class PlaceTablesTool
{
    private readonly AcadBridgeService _acad;
    private const string LAYER = "GEOTECH_TABLES";

    public PlaceTablesTool(AcadBridgeService acad) => _acad = acad;

    [McpServerTool(Name = "geotech_place_tables")]
    [Description(
        "Draws coordinate summary tables in AutoCAD model space. " +
        "One table per test type group, auto-positioned to the right of the drawing extents.")]
    public string PlaceTables(
        [Description("JSON array of GeoTestDto objects.")]
        string testsJson,

        [Description(
            "X coordinate where the first table will be placed. " +
            "If omitted, auto-calculated as max X of all points + 300 units.")]
        double? startX = null,

        [Description("Y coordinate for the first table. Default: max Y of all points.")]
        double? startY = null)
    {
        List<GeoTestDto> tests;
        try
        {
            tests = JsonSerializer.Deserialize<List<GeoTestDto>>(testsJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = $"Invalid testsJson: {ex.Message}" });
        }

        if (tests.Count == 0)
            return JsonSerializer.Serialize(new { status = "error", message = "tests array is empty." });

        try
        {
            _acad.EnsureLayer(LAYER);

            double tableX = startX ?? (tests.Max(t => t.X) + 300);
            double tableY = startY ?? tests.Max(t => t.Y);

            var grouped = tests.GroupBy(t => t.ConfigCode).ToList();
            int placed  = 0;

            foreach (var group in grouped)
            {
                double y = tableY - placed * (group.Count() + 3) * 3.5;

                // Title
                _acad.AddText($"--- {group.Key} COORDINATES ---", tableX, y, 2.5, LAYER);
                y -= 4;
                _acad.AddText("MARKED          EASTING          NORTHING", tableX, y, 2.0, LAYER);
                y -= 3;

                foreach (var t in group.OrderBy(x => x.Id))
                {
                    _acad.AddText($"{t.Id,-15}  {t.X,12:F3}  {t.Y,12:F3}", tableX, y, 2.0, LAYER);
                    y -= 3;
                }

                placed++;
            }

            return JsonSerializer.Serialize(new { status = "ok", tables_placed = placed });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
        }
    }
}


// ─── GetRoadCenterlineTool ────────────────────────────────
[McpServerToolType]
public sealed class GetRoadCenterlineTool
{
    private readonly AcadBridgeService _acad;

    public GetRoadCenterlineTool(AcadBridgeService acad) => _acad = acad;

    [McpServerTool(Name = "geotech_get_road_centerline")]
    [Description(
        "Reads all ROAD-layer polylines from the active AutoCAD drawing and " +
        "returns sampled midpoints for road-centreline placement. " +
        "Used internally by geotech_generate_tests for CBR linear tests.")]
    public string GetRoadCenterline(
        [Description("Sample spacing along road polylines in drawing units. Default: 50")]
        double spacing = 50)
    {
        try
        {
            var roads = _acad.GetPolylines("ROAD");

            if (roads.Count == 0)
                return JsonSerializer.Serialize(new
                {
                    status  = "ok",
                    count   = 0,
                    roads   = Array.Empty<object>(),
                    message = "No ROAD-layer polylines found in the drawing.",
                });

            var result = roads.Select(r =>
            {
                var pts = SamplePolyline(r.Vertices, spacing);
                return new { layer = r.Layer, point_count = pts.Count, points = pts };
            }).ToList();

            return JsonSerializer.Serialize(new
            {
                status = "ok",
                count  = roads.Count,
                roads  = result,
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
        }
    }

    private static List<Point2d> SamplePolyline(List<Point2d> pts, double spacing)
    {
        var result  = new List<Point2d>();
        double len  = 0;
        for (int i = 1; i < pts.Count; i++)
            len += Math.Sqrt(Math.Pow(pts[i].X - pts[i-1].X, 2) + Math.Pow(pts[i].Y - pts[i-1].Y, 2));

        for (double d = spacing / 2; d < len; d += spacing)
        {
            double rem = d;
            for (int i = 1; i < pts.Count; i++)
            {
                double seg = Math.Sqrt(Math.Pow(pts[i].X-pts[i-1].X,2)+Math.Pow(pts[i].Y-pts[i-1].Y,2));
                if (rem <= seg)
                {
                    double t = rem / seg;
                    result.Add(new Point2d
                    {
                        X = pts[i-1].X + t*(pts[i].X-pts[i-1].X),
                        Y = pts[i-1].Y + t*(pts[i].Y-pts[i-1].Y),
                    });
                    break;
                }
                rem -= seg;
            }
        }
        return result;
    }
}


// ─── GetEncroachmentsTool ─────────────────────────────────
[McpServerToolType]
public sealed class GetEncroachmentsTool
{
    private readonly AcadBridgeService _acad;

    public GetEncroachmentsTool(AcadBridgeService acad) => _acad = acad;

    [McpServerTool(Name = "geotech_get_encroachments")]
    [Description(
        "Scans the active AutoCAD drawing for all closed LWPOLYLINE entities " +
        "on layers containing 'ENCROACH' and returns their vertex arrays.")]
    public string GetEncroachments()
    {
        try
        {
            var raw = _acad.GetEncroachmentPolylines();

            var result = raw.Select(e => new EncroachmentDto
            {
                Layer    = e.Layer,
                Vertices = e.Vertices,
            }).ToList();

            return JsonSerializer.Serialize(new
            {
                status    = "ok",
                count     = result.Count,
                polylines = result,
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
        }
    }
}


// ─── RunLayoutTool — orchestrator ────────────────────────
[McpServerToolType]
public sealed class RunLayoutTool
{
    private readonly TestConfigStore    _store;
    private readonly AcadBridgeService  _acad;
    private readonly ExcelExportService _excel;

    public RunLayoutTool(
        TestConfigStore store,
        AcadBridgeService acad,
        ExcelExportService excel)
    {
        _store = store;
        _acad  = acad;
        _excel = excel;
    }

    [McpServerTool(Name = "geotech_run_layout")]
    [Description(
        "Main orchestrator. Runs the full geotechnical layout pipeline: " +
        "reads configs, selects plot boundaries, generates test points, " +
        "draws symbols in AutoCAD, exports Excel, and places coordinate tables. " +
        "Equivalent to the GEOTECH_RUN AutoCAD command. " +
        "Call geotech_set_configs before this.")]
    public string RunLayout(
        [Description("Layer name substring for plot boundaries. Default: PLOT")]
        string plotLayerFilter = "PLOT",

        [Description("Output Excel path. Default: Desktop\\GeotechTests.xlsx")]
        string? excelPath = null,

        [Description("Auto-place coordinate tables to the right of drawing extents. Default: true")]
        bool autoPlaceTables = true)
    {
        var (configs, includeEncroachment) = _store.Get();

        if (configs.Count == 0)
            return JsonSerializer.Serialize(new
            {
                status  = "error",
                message = "No configs loaded. Call geotech_set_configs first.",
            });

        try
        {
            // 1. Read plot boundaries
            var boundaries = _acad.GetPolylines(plotLayerFilter);
            if (boundaries.Count == 0)
                return JsonSerializer.Serialize(new
                {
                    status  = "error",
                    message = $"No plot boundaries found on layer '{plotLayerFilter}'.",
                });

            // 2. Read encroachments
            List<List<Point2d>> encroachments = [];
            if (!includeEncroachment)
                encroachments = _acad.GetEncroachmentPolylines().Select(e => e.Vertices).ToList();

            // 3. Read roads
            var roads = _acad.GetPolylines("ROAD").Select(r => r.Vertices).ToList();

            // 4. Generate tests (inline — mirrors GenerateTestsTool logic)
            var allTests  = new List<GeoTestDto>();
            int idCounter = 1;

            foreach (var config in configs)
            {
                if (config.IsLinear && config.Code.StartsWith("CBR", StringComparison.OrdinalIgnoreCase))
                    allTests.AddRange(PlaceCbrLinear(config, roads, encroachments, ref idCounter));
                else
                    allTests.AddRange(PlaceHexGrid(config, boundaries.Select(b => b.Vertices).ToList(), encroachments, ref idCounter));
            }

            // 5. Draw in AutoCAD
            _acad.EnsureLayer("GEOTECH_TESTS");
            _acad.EnsureLayer("GEOTECH_TABLES");

            foreach (var t in allTests)
            {
                _acad.AddCircle(t.X, t.Y, 2.5, "GEOTECH_TESTS");
                _acad.AddText(t.Id, t.X + 3, t.Y + 1, 2.0, "GEOTECH_TESTS");
            }

            // 6. Export Excel
            var xlPath = excelPath
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "GeotechTests.xlsx");
            _excel.Export(allTests, xlPath);

            // 7. Place tables
            if (autoPlaceTables && allTests.Count > 0)
            {
                double tableX = allTests.Max(t => t.X) + 300;
                double tableY = allTests.Max(t => t.Y);

                foreach (var group in allTests.GroupBy(t => t.ConfigCode))
                {
                    _acad.AddText($"--- {group.Key} COORDINATES ---", tableX, tableY, 2.5, "GEOTECH_TABLES");
                    tableY -= 4;
                    foreach (var t in group.OrderBy(x => x.Id))
                    {
                        _acad.AddText($"{t.Id}  {t.X:F3}  {t.Y:F3}", tableX, tableY, 2.0, "GEOTECH_TABLES");
                        tableY -= 3;
                    }
                    tableY -= 5;
                }
            }

            return JsonSerializer.Serialize(new
            {
                status           = "ok",
                tests_generated  = allTests.Count,
                boundaries_used  = boundaries.Count,
                encroachments    = encroachments.Count,
                excel_path       = xlPath,
                tables_placed    = autoPlaceTables,
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
        }
    }

    // shared geometry (same as GenerateTestsTool)
    private static List<GeoTestDto> PlaceHexGrid(TestConfigDto c, List<List<Point2d>> plots, List<List<Point2d>> encrList, ref int id)
    {
        var result = new List<GeoTestDto>();
        if (plots.Count == 0) return result;
        double spacing = Math.Max(Math.Sqrt(c.Area * 4047.0 / (Math.Sqrt(3)/2.0)), 10.0);
        double minX = plots.SelectMany(p=>p).Min(p=>p.X), minY = plots.SelectMany(p=>p).Min(p=>p.Y);
        double maxX = plots.SelectMany(p=>p).Max(p=>p.X), maxY = plots.SelectMany(p=>p).Max(p=>p.Y);
        double rowH = spacing * Math.Sqrt(3)/2.0;
        for (double y = minY; y <= maxY+rowH; y += rowH)
        {
            int ri = (int)Math.Round((y-minY)/rowH);
            double xOff = ri%2==0 ? 0 : spacing/2.0;
            for (double x = minX+xOff; x <= maxX+spacing; x += spacing)
            {
                var pt = new Point2d{X=x,Y=y};
                if (!plots.Any(p=>PIP(pt,p))) continue;
                if (encrList.Any(p=>PIP(pt,p))) continue;
                result.Add(new GeoTestDto{Id=$"{c.Code}-{id++}",Type=ParseType(c.Code),X=Math.Round(x,3),Y=Math.Round(y,3),ConfigCode=c.Code,ColorIndex=c.ColorIndex,TrueColor=c.TrueColor});
            }
        }
        return result;
    }
    private static List<GeoTestDto> PlaceCbrLinear(TestConfigDto c, List<List<Point2d>> roads, List<List<Point2d>> encrList, ref int id)
    {
        var result = new List<GeoTestDto>(); double sp = Math.Max(c.Area,5.0);
        foreach (var road in roads)
        {
            if (road.Count<2) continue;
            double acc=sp/2.0, len=PolyLen(road);
            while (acc<len)
            {
                var pt=PtAtDist(road,acc); acc+=sp;
                if (encrList.Any(p=>PIP(pt,p))) continue;
                result.Add(new GeoTestDto{Id=$"{c.Code}-{id++}",Type=TestType.CBR,X=Math.Round(pt.X,3),Y=Math.Round(pt.Y,3),ConfigCode=c.Code,ColorIndex=c.ColorIndex,TrueColor=c.TrueColor});
            }
        }
        return result;
    }
    private static bool PIP(Point2d pt, List<Point2d> poly){bool ins=false;int j=poly.Count-1;for(int i=0;i<poly.Count;i++){var pi=poly[i];var pj=poly[j];if(((pi.Y>pt.Y)!=(pj.Y>pt.Y))&&pt.X<(pj.X-pi.X)*(pt.Y-pi.Y)/(pj.Y-pi.Y)+pi.X)ins=!ins;j=i;}return ins;}
    private static double PolyLen(List<Point2d> pts){double l=0;for(int i=1;i<pts.Count;i++)l+=Math.Sqrt(Math.Pow(pts[i].X-pts[i-1].X,2)+Math.Pow(pts[i].Y-pts[i-1].Y,2));return l;}
    private static Point2d PtAtDist(List<Point2d> pts,double dist){double rem=dist;for(int i=1;i<pts.Count;i++){double seg=Math.Sqrt(Math.Pow(pts[i].X-pts[i-1].X,2)+Math.Pow(pts[i].Y-pts[i-1].Y,2));if(rem<=seg){double t=rem/seg;return new Point2d{X=pts[i-1].X+t*(pts[i].X-pts[i-1].X),Y=pts[i-1].Y+t*(pts[i].Y-pts[i-1].Y)};}rem-=seg;}return pts[^1];}
    private static TestType ParseType(string c){c=c.ToUpper();if(c.StartsWith("BH"))return TestType.BH;if(c.StartsWith("CBR"))return TestType.CBR;if(c.StartsWith("ERT"))return TestType.ERT;if(c.StartsWith("LLT"))return TestType.LLT;if(c.StartsWith("POT"))return TestType.POT;return TestType.TP;}
}
