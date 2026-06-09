using System.Text.Json;
using GeotechMCP.Services;
using ModelContextProtocol.Server;

namespace GeotechMCP.Resources;

// ── geotech://data-maps ───────────────────────────────────
[McpServerResourceType]
public sealed class DataMapsResource
{
    private readonly PdfExtractorService _extractor;
    public DataMapsResource(PdfExtractorService extractor) => _extractor = extractor;

    [McpServerResource(UriTemplate = "geotech://data-maps", Name = "Geotech Data Maps", MimeType = "application/json")]
    public string GetDataMaps()
        => JsonSerializer.Serialize(_extractor.GetAllDataMaps(), new JsonSerializerOptions { WriteIndented = true });
}

// ── geotech://test-configs ────────────────────────────────
[McpServerResourceType]
public sealed class TestConfigsResource
{
    private readonly TestConfigStore _store;
    public TestConfigsResource(TestConfigStore store) => _store = store;

    [McpServerResource(UriTemplate = "geotech://test-configs", Name = "Test Configs", MimeType = "application/json")]
    public string GetTestConfigs()
    {
        var (configs, includeEncroachment) = _store.Get();
        return JsonSerializer.Serialize(new { configs, include_encroachment = includeEncroachment },
            new JsonSerializerOptions { WriteIndented = true });
    }
}

// ── geotech://test-types ──────────────────────────────────
[McpServerResourceType]
public sealed class TestTypesResource
{
    [McpServerResource(UriTemplate = "geotech://test-types", Name = "Supported Test Types", MimeType = "application/json")]
    public string GetTestTypes()
        => JsonSerializer.Serialize(new
        {
            test_types = new[]
            {
                new { code = "BH",  name = "Borehole",                placement = "hex-grid",       notes = "Use BH(3m) for 3m depth variant" },
                new { code = "ERT", name = "Electrical Resistivity",  placement = "hex-grid",       notes = "" },
                new { code = "CBR", name = "California Bearing Ratio",placement = "road-centreline",notes = "Set isLinear=true in config" },
                new { code = "LLT", name = "Load Test",               placement = "hex-grid",       notes = "" },
                new { code = "POT", name = "Plate Load Test",         placement = "hex-grid",       notes = "" },
                new { code = "TP",  name = "Trial Pit",               placement = "hex-grid",       notes = "" },
            }
        }, new JsonSerializerOptions { WriteIndented = true });
}
