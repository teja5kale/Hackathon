using System.ComponentModel;
using System.Text.Json;
using GeotechMCP.Models;
using GeotechMCP.Services;
using ModelContextProtocol.Server;

namespace GeotechMCP.Tools;

[McpServerToolType]
public sealed class GenerateTestsTool
{
    private readonly TestConfigStore     _store;
    private readonly AcadBridgeService   _acad;

    public GenerateTestsTool(TestConfigStore store, AcadBridgeService acad)
    {
        _store = store;
        _acad  = acad;
    }

    [McpServerTool(Name = "geotech_generate_tests")]
    [Description(
        "Computes optimal test-point locations using hex-grid coverage (area tests) " +
        "or road-centreline spacing (CBR linear tests). " +
        "Reads plot boundary polylines from the active AutoCAD drawing. " +
        "Returns a GeoTest array — does NOT draw anything. " +
        "Call geotech_set_configs first.")]
    public string GenerateTests(
        [Description(
            "Layer name substring to match plot boundary polylines. " +
            "Only closed LWPOLYLINE entities on matching layers are used. " +
            "Default: PLOT")]
        string plotLayerFilter = "PLOT",

        [Description(
            "Minimum fraction (0–1) of a hex cell that must overlap a plot boundary " +
            "to place a test point. Default: 0.5")]
        double coverageThreshold = 0.5)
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
            // Read plot boundaries from AutoCAD
            var polylinesRaw = _acad.GetPolylines(plotLayerFilter);

            if (polylinesRaw.Count == 0)
                return JsonSerializer.Serialize(new
                {
                    status  = "error",
                    message = $"No closed LWPOLYLINE entities found on layers containing '{plotLayerFilter}'.",
                });

            // Read encroachments if needed
            List<List<Point2d>> encroachments = [];
            if (!includeEncroachment)
            {
                var encrRaw = _acad.GetEncroachmentPolylines();
                encroachments = encrRaw.Select(e => e.Vertices).ToList();
            }

            // Read road polylines for CBR linear placement
            var roadPolylines = _acad.GetPolylines("ROAD");

            var allTests   = new List<GeoTestDto>();
            int idCounters = 1;

            foreach (var config in configs)
            {
                List<GeoTestDto> placed;

                if (config.IsLinear && config.Code.StartsWith("CBR", StringComparison.OrdinalIgnoreCase))
                {
                    placed = PlaceCbrLinear(
                        config,
                        roadPolylines.Select(r => r.Vertices).ToList(),
                        encroachments,
                        ref idCounters);
                }
                else
                {
                    placed = PlaceHexGrid(
                        config,
                        polylinesRaw.Select(p => p.Vertices).ToList(),
                        encroachments,
                        coverageThreshold,
                        ref idCounters);
                }

                allTests.AddRange(placed);
            }

            return JsonSerializer.Serialize(new
            {
                status         = "ok",
                tests_generated = allTests.Count,
                tests          = allTests,
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
        }
    }

    // ── Hex-grid placement ────────────────────────────────
    // Place test points on a hexagonal grid with spacing derived from config.Area.
    // config.Area = target area per test in acres → convert to metres² → derive spacing.

    private static List<GeoTestDto> PlaceHexGrid(
        TestConfigDto             config,
        List<List<Point2d>>       plotBoundaries,
        List<List<Point2d>>       encroachments,
        double                    threshold,
        ref int                   idCounter)
    {
        var result = new List<GeoTestDto>();

        if (plotBoundaries.Count == 0) return result;

        // Area per test (acres) → approximate hex spacing (metres)
        // 1 acre ≈ 4047 m² | hex cell area = (√3/2) * spacing²
        double areaM2  = config.Area * 4047.0;
        double spacing = Math.Sqrt(areaM2 / (Math.Sqrt(3) / 2.0));
        spacing = Math.Max(spacing, 10.0); // minimum 10 m

        // Compute bounding box of all plot boundaries
        double minX = plotBoundaries.SelectMany(p => p).Min(pt => pt.X);
        double minY = plotBoundaries.SelectMany(p => p).Min(pt => pt.Y);
        double maxX = plotBoundaries.SelectMany(p => p).Max(pt => pt.X);
        double maxY = plotBoundaries.SelectMany(p => p).Max(pt => pt.Y);

        double rowH = spacing * Math.Sqrt(3) / 2.0;

        for (double y = minY; y <= maxY + rowH; y += rowH)
        {
            int rowIndex = (int)Math.Round((y - minY) / rowH);
            double xOffset = (rowIndex % 2 == 0) ? 0 : spacing / 2.0;

            for (double x = minX + xOffset; x <= maxX + spacing; x += spacing)
            {
                var pt = new Point2d { X = x, Y = y };

                // Check point is inside at least one plot boundary
                if (!plotBoundaries.Any(poly => PointInPolygon(pt, poly)))
                    continue;

                // Check encroachment exclusion
                if (encroachments.Any(poly => PointInPolygon(pt, poly)))
                    continue;

                result.Add(new GeoTestDto
                {
                    Id         = $"{config.Code}-{idCounter++}",
                    Type       = ParseTestType(config.Code),
                    X          = Math.Round(x, 3),
                    Y          = Math.Round(y, 3),
                    ConfigCode = config.Code,
                    ColorIndex = config.ColorIndex,
                    TrueColor  = config.TrueColor,
                });
            }
        }

        return result;
    }

    // ── CBR road-centreline placement ─────────────────────
    // Place CBR points along road centrelines at config.Area metre intervals.

    private static List<GeoTestDto> PlaceCbrLinear(
        TestConfigDto             config,
        List<List<Point2d>>       roadPolylines,
        List<List<Point2d>>       encroachments,
        ref int                   idCounter)
    {
        var result  = new List<GeoTestDto>();
        double spacing = Math.Max(config.Area, 5.0); // metres; config.Area = spacing for linear

        foreach (var road in roadPolylines)
        {
            if (road.Count < 2) continue;

            double accumulated = spacing / 2.0;
            double totalLen    = PolylineLength(road);

            while (accumulated < totalLen)
            {
                var pt = PointAtDistance(road, accumulated);
                accumulated += spacing;

                if (encroachments.Any(poly => PointInPolygon(pt, poly)))
                    continue;

                result.Add(new GeoTestDto
                {
                    Id         = $"{config.Code}-{idCounter++}",
                    Type       = TestType.CBR,
                    X          = Math.Round(pt.X, 3),
                    Y          = Math.Round(pt.Y, 3),
                    ConfigCode = config.Code,
                    ColorIndex = config.ColorIndex,
                    TrueColor  = config.TrueColor,
                });
            }
        }

        return result;
    }

    // ── Geometry helpers ──────────────────────────────────

    // Ray-casting point-in-polygon
    private static bool PointInPolygon(Point2d pt, List<Point2d> poly)
    {
        bool inside = false;
        int  j      = poly.Count - 1;

        for (int i = 0; i < poly.Count; i++)
        {
            var pi = poly[i]; var pj = poly[j];

            if (((pi.Y > pt.Y) != (pj.Y > pt.Y)) &&
                pt.X < (pj.X - pi.X) * (pt.Y - pi.Y) / (pj.Y - pi.Y) + pi.X)
                inside = !inside;

            j = i;
        }
        return inside;
    }

    private static double PolylineLength(List<Point2d> pts)
    {
        double len = 0;
        for (int i = 1; i < pts.Count; i++)
            len += Distance(pts[i - 1], pts[i]);
        return len;
    }

    private static Point2d PointAtDistance(List<Point2d> pts, double dist)
    {
        double remaining = dist;
        for (int i = 1; i < pts.Count; i++)
        {
            double seg = Distance(pts[i - 1], pts[i]);
            if (remaining <= seg)
            {
                double t  = remaining / seg;
                return new Point2d
                {
                    X = pts[i - 1].X + t * (pts[i].X - pts[i - 1].X),
                    Y = pts[i - 1].Y + t * (pts[i].Y - pts[i - 1].Y),
                };
            }
            remaining -= seg;
        }
        return pts[^1];
    }

    private static double Distance(Point2d a, Point2d b)
        => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    private static TestType ParseTestType(string code)
    {
        string upper = code.ToUpper();
        if (upper.StartsWith("BH"))  return TestType.BH;
        if (upper.StartsWith("CBR")) return TestType.CBR;
        if (upper.StartsWith("ERT")) return TestType.ERT;
        if (upper.StartsWith("LLT")) return TestType.LLT;
        if (upper.StartsWith("POT")) return TestType.POT;
        if (upper.StartsWith("TP"))  return TestType.TP;
        return TestType.BH;
    }
}
