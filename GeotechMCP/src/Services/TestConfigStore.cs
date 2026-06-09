using GeotechMCP.Models;

namespace GeotechMCP.Services;

/// <summary>
/// Thread-safe in-memory config store.
/// Replaces the static <c>GeotechMain.Configs</c> / <c>IncludeEncroachment</c>.
/// </summary>
public sealed class TestConfigStore
{
    private readonly object _lock = new();

    private List<TestConfigDto> _configs           = [];
    private bool                _includeEncroachment;

    public void Set(List<TestConfigDto> configs, bool includeEncroachment)
    {
        lock (_lock)
        {
            _configs              = configs;
            _includeEncroachment  = includeEncroachment;
        }
    }

    public (List<TestConfigDto> Configs, bool IncludeEncroachment) Get()
    {
        lock (_lock)
            return (new List<TestConfigDto>(_configs), _includeEncroachment);
    }

    public bool HasConfigs()
    {
        lock (_lock) return _configs.Count > 0;
    }
}
