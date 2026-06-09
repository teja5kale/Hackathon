using System.Text.Json.Serialization;

namespace GeotechMCP.Models;

// ── TestType enum ─────────────────────────────────────────
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestType { BH, ERT, CBR, LLT, POT, TP }

// ── Mirrors GeotechTestConfig (serializable, no WPF deps) ─
public sealed class TestConfigDto
{
    public string   Name        { get; init; } = "";
    public string   Code        { get; init; } = "";   // e.g. "BH", "CBR", "BH(3m)"
    public double   Area        { get; init; }          // acres (grid) or metres spacing (linear)
    public bool     IsLinear    { get; init; }          // true = road-centreline placement
    public short    ColorIndex  { get; init; }          // AutoCAD ACI colour index
    public string?  TrueColor   { get; init; }          // hex RGB override e.g. "FF0000"
}

// ── Mirrors GeoTest ───────────────────────────────────────
public sealed class GeoTestDto
{
    public string   Id          { get; init; } = "";    // "BH-1", "CBR-4" …
    public TestType Type        { get; init; }
    public double   X           { get; init; }
    public double   Y           { get; init; }
    public double   Depth       { get; init; }          // metres; BH only
    public string   ConfigCode  { get; init; } = "";
    public short    ColorIndex  { get; init; }
    public string?  TrueColor   { get; init; }
}

// ── Road centreline point ─────────────────────────────────
public sealed class Point2d
{
    public double X { get; init; }
    public double Y { get; init; }
}

// ── Encroachment polyline ─────────────────────────────────
public sealed class EncroachmentDto
{
    public string         Layer    { get; init; } = "";
    public List<Point2d>  Vertices { get; init; } = [];
}
