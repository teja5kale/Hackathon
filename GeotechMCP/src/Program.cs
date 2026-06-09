using GeotechMCP.Services;
using GeotechMCP.Tools;
using GeotechMCP.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Warning);

// ── Singleton services ────────────────────────────────────
builder.Services.AddSingleton<AcadBridgeService>();
builder.Services.AddSingleton<PdfExtractorService>();
builder.Services.AddSingleton<TestConfigStore>();
builder.Services.AddSingleton<ExcelExportService>();

// ── MCP server ────────────────────────────────────────────
// ServerInfo is set by configuring McpServerOptions directly via the DI options pattern.
// This avoids any namespace ambiguity with the Implementation type across SDK versions.
builder.Services.Configure<McpServerOptions>(o =>
{
    o.ServerInfo = new() { Name = "geotech-mcp-server", Version = "1.0.0" };
});

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()

    // ── Tools (9) ─────────────────────────────────────────
    .WithTools<RunLayoutTool>()
    .WithTools<GenerateTestsTool>()
    .WithTools<DrawTestsTool>()
    .WithTools<ExportExcelTool>()
    .WithTools<PlaceTablesTool>()
    .WithTools<ExtractPdfTool>()
    .WithTools<GetRoadCenterlineTool>()
    .WithTools<GetEncroachmentsTool>()
    .WithTools<SetConfigsTool>()

    // ── Resources (3) ─────────────────────────────────────
    .WithResources<DataMapsResource>()
    .WithResources<TestConfigsResource>()
    .WithResources<TestTypesResource>();

var host = builder.Build();
await host.RunAsync();