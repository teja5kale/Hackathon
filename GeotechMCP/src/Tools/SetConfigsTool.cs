using System.ComponentModel;
using System.Text.Json;
using GeotechMCP.Models;
using GeotechMCP.Services;
using ModelContextProtocol.Server;

namespace GeotechMCP.Tools;

[McpServerToolType]
public sealed class SetConfigsTool
{
    private readonly TestConfigStore _store;

    public SetConfigsTool(TestConfigStore store) => _store = store;

    [McpServerTool(Name = "geotech_set_configs")]
    [Description(
        "Persists geotechnical test configurations for the current session. " +
        "Must be called before geotech_generate_tests or geotech_run_layout. " +
        "Accepts an array of test config objects and an encroachment flag.")]
    public string SetConfigs(
        [Description(
            "JSON array of test config objects. " +
            "Each object: { name, code, area, isLinear, colorIndex, trueColor? }. " +
            "code must be one of: BH, ERT, CBR, LLT, POT, TP (or BH(3m) style for depth variants). " +
            "area = spacing in acres (grid tests) or metres (CBR linear). " +
            "isLinear = true only for CBR road-centreline placement.")]
        string configsJson,

        [Description("When true, test points inside encroachment polylines are included. Default false.")]
        bool includeEncroachment = false)
    {
        List<TestConfigDto> configs;

        try
        {
            configs = JsonSerializer.Deserialize<List<TestConfigDto>>(configsJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new ArgumentException("Deserialized to null.");
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new
            {
                status   = "error",
                message  = $"Invalid configsJson: {ex.Message}",
            });
        }

        if (configs.Count == 0)
            return JsonSerializer.Serialize(new { status = "error", message = "configs array is empty." });

        _store.Set(configs, includeEncroachment);

        return JsonSerializer.Serialize(new
        {
            status               = "ok",
            configs_set          = configs.Count,
            include_encroachment = includeEncroachment,
            codes                = configs.Select(c => c.Code).ToArray(),
        });
    }
}
