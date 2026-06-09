using System.Runtime.InteropServices;
using GeotechMCP.Models;
using Microsoft.Extensions.Logging;

namespace GeotechMCP.Services;

/// <summary>
/// Bridges MCP tool calls to a running AutoCAD instance via COM automation.
/// Uses Activator.CreateInstance / Marshal.GetActiveObject workaround for .NET 8
/// (Marshal.GetActiveObject was removed from .NET Core — we P/Invoke it directly).
/// </summary>
public sealed class AcadBridgeService : IDisposable
{
    private readonly ILogger<AcadBridgeService> _log;
    private dynamic? _acadApp;

    public AcadBridgeService(ILogger<AcadBridgeService> log) => _log = log;

    // ── P/Invoke GetActiveObject (removed from .NET 8 Marshal) ───
    [DllImport("oleaut32.dll", PreserveSig = false)]
    private static extern void GetActiveObject(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rclsid,
        IntPtr pvReserved,
        [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);

    private static dynamic GetActiveComObject(string progId)
    {
        // Convert ProgID → CLSID → call GetActiveObject
        var clsid = Type.GetTypeFromProgID(progId)?.GUID
            ?? throw new InvalidOperationException($"ProgID not registered: {progId}");

        GetActiveObject(clsid, IntPtr.Zero, out object obj);
        return (dynamic)obj;
    }

    // ── Connection ────────────────────────────────────────

    public dynamic GetApp()
    {
        if (_acadApp is not null)
        {
            try { _ = _acadApp.Name; return _acadApp; }
            catch { _acadApp = null; }
        }

        // Try ProgIDs from newest to oldest AutoCAD
        string[] progIds =
        [
            "AutoCAD.Application.25",   // 2025
            "AutoCAD.Application.24",   // 2024
            "AutoCAD.Application.23",   // 2023
            "AutoCAD.Application.22",   // 2022
            "AutoCAD.Application.21",   // 2021
            "AutoCAD.Application.20",   // 2020
            "AutoCAD.Application",      // generic fallback
        ];

        foreach (var progId in progIds)
        {
            try
            {
                _acadApp = GetActiveComObject(progId);
                _log.LogInformation("Attached to AutoCAD via {ProgId}", progId);
                return _acadApp!;
            }
            catch { /* try next */ }
        }

        throw new InvalidOperationException(
            "AutoCAD is not running. Please open AutoCAD with a drawing before calling this tool.");
    }

    public dynamic GetActiveDocument() => GetApp().ActiveDocument;

    public dynamic GetModelSpace()
    {
        var doc = GetActiveDocument();
        return doc.ModelSpace;
    }

    // ── Layer helpers ─────────────────────────────────────

    public void EnsureLayer(string name, short colorIndex = 7)
    {
        var doc    = GetActiveDocument();
        var layers = doc.Layers;
        try   { _ = layers.Item(name); }
        catch
        {
            var layer = layers.Add(name);
            layer.Color = colorIndex;
            _log.LogInformation("Created layer '{Layer}'", name);
        }
    }

    // ── Drawing helpers ───────────────────────────────────

    public void AddText(string text, double x, double y, double height, string layer)
    {
        var ms      = GetModelSpace();
        double[] pt = [x, y, 0];
        var txt     = ms.AddText(text, pt, height);
        txt.Layer   = layer;
    }

    public void AddCircle(double x, double y, double radius, string layer)
    {
        var ms      = GetModelSpace();
        double[] pt = [x, y, 0];
        var circle  = ms.AddCircle(pt, radius);
        circle.Layer = layer;
    }

    public void SendCommand(string command)
    {
        var doc = GetActiveDocument();
        doc.SendCommand(command + "\n");
    }

    // ── Polyline reader ───────────────────────────────────

    /// <summary>
    /// Returns all LWPOLYLINE entities whose layer contains <paramref name="layerFilter"/>.
    /// For plot/road layers: only closed polylines are returned.
    /// For encroachment layers: both closed and open polylines are returned
    /// (open encroachment boundaries are still valid exclusion zones).
    /// </summary>
    public List<(string Layer, List<Point2d> Vertices)> GetPolylines(
        string layerFilter,
        bool requireClosed = true)
    {
        var result = new List<(string, List<Point2d>)>();
        var ms     = GetModelSpace();

        foreach (var ent in ms)
        {
            try
            {
                // ── Entity type check ─────────────────────────────
                // AutoCAD COM returns EntityName = "AcDbPolyline" for LWPOLYLINEs.
                // We also accept the ObjectName and .NET type name as fallbacks
                // because different AutoCAD versions use different COM type wrappers.
                string entityName = "";
                try { entityName = (string)ent.EntityName; } catch { }

                string dotnetName = ((object)ent).GetType().Name;

                bool isLwPolyline =
                    entityName.Contains("Polyline",   StringComparison.OrdinalIgnoreCase) ||
                    entityName.Contains("LWPolyline", StringComparison.OrdinalIgnoreCase) ||
                    dotnetName.Contains("Polyline",   StringComparison.OrdinalIgnoreCase) ||
                    dotnetName.Contains("LWPolyline", StringComparison.OrdinalIgnoreCase);

                if (!isLwPolyline) continue;

                // ── Layer filter ──────────────────────────────────
                string layer = (string)ent.Layer;
                if (!layer.ToUpper().Contains(layerFilter.ToUpper()))
                    continue;

                // ── Closed check (skipped for encroachment) ───────
                bool isClosed = false;
                try { isClosed = (bool)ent.Closed; } catch { }

                if (requireClosed && !isClosed) continue;

                // ── Extract vertices ──────────────────────────────
                var coords = (double[])ent.Coordinates;
                var pts    = new List<Point2d>();
                for (int i = 0; i + 1 < coords.Length; i += 2)
                    pts.Add(new Point2d { X = coords[i], Y = coords[i + 1] });

                if (pts.Count >= 2)
                    result.Add((layer, pts));
            }
            catch { /* skip entities that throw */ }
        }

        return result;
    }

    /// <summary>
    /// Convenience overload for encroachment polylines — accepts open polylines too.
    /// </summary>
    public List<(string Layer, List<Point2d> Vertices)> GetEncroachmentPolylines()
        => GetPolylines("ENCROACH", requireClosed: false);

    public void Dispose() => _acadApp = null;
}
