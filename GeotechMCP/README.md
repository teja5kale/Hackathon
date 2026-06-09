# Geotech Layout Automation — MCP Server

## Project Structure

```
GeotechMCP/
├── src/
│   ├── GeotechMCP.csproj
│   ├── Program.cs                    ← Server entry point (stdio transport)
│   ├── Models/
│   │   └── DomainModels.cs           ← GeoTestDto, TestConfigDto, TestType
│   ├── Services/
│   │   ├── TestConfigStore.cs        ← Thread-safe config store
│   │   ├── AcadBridgeService.cs      ← AutoCAD COM automation bridge
│   │   ├── PdfExtractorService.cs    ← iText7 PDF parser
│   │   └── ExcelExportService.cs     ← ClosedXML .xlsx export
│   ├── Tools/
│   │   ├── SetConfigsTool.cs         ← geotech_set_configs
│   │   ├── ExtractPdfTool.cs         ← geotech_extract_pdf
│   │   ├── GenerateTestsTool.cs      ← geotech_generate_tests
│   │   └── AllTools.cs               ← remaining 6 tools + orchestrator
│   └── Resources/
│       └── AllResources.cs           ← 3 MCP resources
└── README.md
```

## Prerequisites

- .NET 8 SDK
- AutoCAD 2020+ (must be running with a drawing open for AutoCAD tools)

## Build & Run

```bash
cd src
dotnet restore
dotnet build
dotnet run
```

## Claude Desktop Integration

Add to `%APPDATA%\Claude\claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "geotech": {
      "command": "dotnet",
      "args": ["run", "--project", "C:\\path\\to\\GeotechMCP\\src\\GeotechMCP.csproj"],
      "env": {}
    }
  }
}
```

Or after publishing (`dotnet publish -c Release`):

```json
{
  "mcpServers": {
    "geotech": {
      "command": "C:\\path\\to\\publish\\GeotechMCP.exe",
      "args": []
    }
  }
}
```

## Example Claude Conversation

```
You: Extract the geotechnical data from C:\Reports\Site_A_Geotech.pdf

Claude: [calls geotech_extract_pdf]
→ Found 3 table types: BH, CBR, ERT — 47 rows total

You: Set up configs: BH every 2 acres, CBR every 50m along roads, ERT every 3 acres

Claude: [calls geotech_set_configs]
→ 3 configs set

You: Generate the test layout and draw everything in AutoCAD

Claude: [calls geotech_run_layout]
→ 34 tests placed, Excel exported to Desktop, tables drawn in AutoCAD
```

## MCP Tools Reference

| Tool | Description |
|------|-------------|
| `geotech_run_layout` | Full pipeline orchestrator |
| `geotech_extract_pdf` | Parse PDF → data maps |
| `geotech_generate_tests` | Compute test point locations |
| `geotech_draw_tests` | Draw symbols in AutoCAD |
| `geotech_export_excel` | Export coordinates to .xlsx |
| `geotech_place_tables` | Draw coordinate tables in AutoCAD |
| `geotech_get_road_centerline` | Read road polylines from drawing |
| `geotech_get_encroachments` | Read encroachment polylines |
| `geotech_set_configs` | Persist test configurations |

## MCP Resources

| Resource URI | Returns |
|---|---|
| `geotech://data-maps` | All parsed PDF data maps |
| `geotech://test-configs` | Current test configurations |
| `geotech://test-types` | Supported test types + placement info |

## Notes

- **AutoCAD COM bridge**: `AcadBridgeService` late-binds to a running AutoCAD instance.
  AutoCAD must be open with a drawing before calling draw/read tools.
- **PDF regex patterns**: Tune the patterns in `PdfExtractorService` to match your
  specific PDF report format (column order, ID prefix style).
- **Excel**: Uses ClosedXML — no Office installation required for export.
