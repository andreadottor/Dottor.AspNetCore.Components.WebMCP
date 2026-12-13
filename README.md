# Dottor.AspNetCore.Components.WebMCP

**Turn your Blazor component methods into tools for AI agents with `[WebMcpTool]`.**

[![CI](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/workflows/ci.yml/badge.svg)](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/vpre/Dottor.AspNetCore.Components.WebMCP.svg)](https://www.nuget.org/packages/Dottor.AspNetCore.Components.WebMCP)
[![MIT license](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/LICENSE)

## Quick start

The **Increment** button and an AI agent can call the same C# method. Both update the counter you see on the page.

After [installing the package](#installation), add `<WebMcpTools Owner="this" />` to an interactive component and mark the methods you want to expose. This `Counter.razor` example uses the .NET 11 SDK.

```razor
@page "/counter"
@using System.ComponentModel
@using Microsoft.AspNetCore.Components.Web
@using Dottor.AspNetCore.Components.WebMCP
@rendermode @(Microsoft.AspNetCore.Components.Web.RenderMode.InteractiveServer)

<WebMcpTools Owner="this" />

<h3>Counter</h3>
<p>Current count: @count</p>

<button @onclick="() => IncrementCounter()">Increment</button>
<button @onclick="ResetCounter">Reset</button>

@code {
    private int count;

    [WebMcpTool]
    [Description("Increments the counter by the specified amount and returns the new count.")]
    private int IncrementCounter(int amount = 1) => count += amount;

    [WebMcpTool]
    [Description("Resets the counter to zero.")]
    private void ResetCounter() => count = 0;

    [WebMcpTool(ReadOnlyHint = true)]
    [Description("Returns the current counter value.")]
    private int GetCurrentCount() => count;
}
```

A WebMCP agent can use the generated tools to handle requests like these.

| User request | Generated tool | Arguments |
| --- | --- | --- |
| Increase the counter by 5 | `increment_counter` | `{"amount":5}` |
| What's the current count? | `get_current_count` | `{}` |
| Reset the counter | `reset_counter` | `{}` |

Click **Increment** once, then call `increment_counter` with `{"amount":5}`. Starting from zero, the page displays **6**.

## Key features

- **Strongly typed tools.** The source generator derives tool names and JSON input and output schemas from your C# methods.
- **Direct calls.** Generated invokers call your methods without reflection and support trimming and WebAssembly AOT.
- **Component lifecycle.** Tools register after interactive rendering and are removed when the component is disposed. Blazor rerenders the component after a tool runs.
- **Browser integration.** The library handles JavaScript interop through WebMCP. You don't need to write JavaScript or host an MCP server.

## Installation

Install the [NuGet package](https://www.nuget.org/packages/Dottor.AspNetCore.Components.WebMCP) in your Blazor project.

```bash
dotnet add package Dottor.AspNetCore.Components.WebMCP --version 0.1.0-preview.chrome.160.1
```

Register WebMCP in `Program.cs` before calling `builder.Build()`.

```csharp
builder.Services.AddWebMcp();
```

For Interactive WebAssembly and Auto apps with prerendering, register the services in both the server and client projects.

**Using the .NET 10 SDK?** Put attributed methods in a partial `.razor.cs` class that explicitly derives from `ComponentBase`. The .NET 11 SDK also supports methods inside `@code` when targeting either .NET 10 or .NET 11. See the [source generator guide](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/source-generator.md).

## Other ways to register tools

| Approach | Use |
| --- | --- |
| [Simple Razor tools](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md#razor-tools) | Declare parameterless, scalar and DTO tools with typed handlers |
| [Advanced Razor and programmatic registration](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md#advanced-razor-registration) | Supply explicit schemas, metadata and handlers, or manage a registration lease |

## Browser compatibility

**Experimental browser API.** This preview targets the [Chrome 160 WebMCP API](https://developer.chrome.com/docs/ai/webmcp/updates). API availability alone does not establish that an agent is connected. See [browser compatibility](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/browser-compatibility.md).

| Compatibility | Preview |
| --- | --- |
| Target browser API | Chrome 160 |
| Required browser API | `document.modelContext.registerTool` |
| Native browsers tested | Chrome for Testing 159 and 160 |
| Tool readiness | Optional `waitForToolsUntil` on supporting browsers |
| Blazor targets | .NET 10 and 11 |

Interactive Server, Interactive WebAssembly and Interactive Auto are supported. Static prerendering renders the page without touching JavaScript.

Preview versions follow `major.minor.patch-preview.chrome.<api>.<revision>`. In `0.1.0-preview.chrome.160.1`, 160 identifies the target API and 1 is the preview revision. Earlier browsers can expose a subset of the API.

To let supporting browsers wait for Blazor startup, load the optional script synchronously inside `<head>` after the base URL. Use it on routes that register tools. A route without registrations may delay discovery for up to ten seconds.

```html
<script src="_content/Dottor.AspNetCore.Components.WebMCP/webmcp-ready.js"></script>
```

## Samples

Run the samples from the repository root with SDK 11.

```bash
dotnet run --project samples/InteractiveServer
dotnet run --project samples/InteractiveWebAssembly
dotnet run --project samples/InteractiveAuto
```

Use the Workspace and Lifecycle pages to try counter, catalog, shopping cart and async tools. The playground can invoke registered handlers locally, even when WebMCP is unavailable.

## Documentation

- [Supported parameter and return types](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/supported-types.md) include scalar values, nullable inputs, supported collections and DTOs with explicit System.Text.Json metadata.
- [Architecture and lifecycle](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/architecture.md) describe scope ownership, dispatcher behavior and the browser boundary.
- [Security](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/security.md) explains input validation, public errors and application authorization.
- [Benchmarks](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/benchmarks.md) cover local C# operations and registry scope costs.
- [Input and output limits](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md#input-and-output-limits) cover the SignalR message budget and WebAssembly interop.
- [Verification](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/verification.md) records the package, browser and release checks.
- [Known limitations](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/limitations.md) records current restrictions and verification boundaries.

## Roadmap

Track revisions to the browser API, expand verified serialization shapes and evaluate declarative form support as the HTML contract matures.

See [Contributing](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/CONTRIBUTING.md) and [MIT license](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/LICENSE).
