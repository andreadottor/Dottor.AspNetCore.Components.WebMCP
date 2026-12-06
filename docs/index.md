# WebMCP for Blazor

Expose tools from interactive Blazor components through the browser's experimental WebMCP API. The NuGet package includes the Razor components, browser adapter and source generator for .NET 10 and .NET 11.

Start with [installation and registration](getting-started.md). Use the [source generator guide](source-generator.md) to expose component methods and the [browser compatibility guide](browser-compatibility.md) to verify native execution.

## Razor API reference

- <xref:Dottor.AspNetCore.Components.WebMCP.WebMcpAction> for parameterless actions.
- <xref:Dottor.AspNetCore.Components.WebMCP.WebMcpFunction`1> for parameterless functions.
- <xref:Dottor.AspNetCore.Components.WebMCP.WebMcpInputTool`2> for scalar and DTO inputs.
- <xref:Dottor.AspNetCore.Components.WebMCP.WebMcpToolAttribute> and <xref:Dottor.AspNetCore.Components.WebMCP.WebMcpTools> for attributed methods.
- <xref:Dottor.AspNetCore.Components.WebMCP.WebMcpTool`2> for advanced Razor registration.
