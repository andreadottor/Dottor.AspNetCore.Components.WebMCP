# Dottor.AspNetCore.Components.WebMCP

**Make your Blazor applications AI-agent ready.**

WebMCP integration for Blazor, enabling AI agents to interact with web applications through strongly typed, source-generated tools. Designed for performance, trimming, and AOT compatibility.

[![CI](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/workflows/ci.yml/badge.svg)](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/workflows/ci.yml)
[![Package target](https://img.shields.io/badge/package-NuGet-004880)](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md)
[![MIT license](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/LICENSE)

## Overview

WebMCP lets the active browser document expose named tools with JSON input schemas to agents. Blazor tools can read or mutate the same component state the user sees. A source generator emits descriptors, schemas and direct invokers at build time. Registration follows interactive rendering and component disposal. The library uses the page's browser API through a static JavaScript module. It needs no MCP server, tool endpoints or MCP transport.

**Experimental browser API.** This preview targets the [Chrome 160 WebMCP API](https://developer.chrome.com/docs/ai/webmcp/updates). API availability alone does not establish that an agent is connected. See [browser compatibility](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/browser-compatibility.md).

| Compatibility | Preview |
| --- | --- |
| Target browser API | Chrome 160 |
| Minimum browser | Feature detection via `document.modelContext.registerTool` |
| Native browsers tested | Chrome for Testing 159 and 160 |
| Tool readiness | Optional `waitForToolsUntil` on supporting browsers |
| Blazor targets | .NET 10 and 11 |

## Installation

The preview package can be built locally with `dotnet pack src/Dottor.AspNetCore.Components.WebMCP -c Release -o artifacts/packages`. Use the following command once the preview is available from a feed.

```bash
dotnet add package Dottor.AspNetCore.Components.WebMCP --version 0.1.0-preview.chrome.160.1
```

Add `builder.Services.AddWebMcp();` to your app. Interactive WebAssembly and Auto apps that prerender must register the services in both server and client projects.

Preview versions follow `major.minor.patch-preview.chrome.<api>.<revision>`. In `0.1.0-preview.chrome.160.1`, 160 identifies the target API and 1 is the preview revision. Earlier browsers can expose a subset of the API.

To let supporting browsers wait for Blazor startup, load the optional script synchronously inside `<head>` after the base URL. Use it on routes that register tools. A route without registrations may delay discovery for up to ten seconds.

```html
<script src="_content/Dottor.AspNetCore.Components.WebMCP/webmcp-ready.js"></script>
```

## Quick start

```razor
@page "/counter"
@using Dottor.AspNetCore.Components.WebMCP
@rendermode @(Microsoft.AspNetCore.Components.Web.RenderMode.InteractiveServer)

<WebMcpAction Name="reset_counter" Description="Resets the counter." Handler="ResetCounter" />
<WebMcpInputTool TInput="int" TResult="int" Name="increment_counter"
                 Description="Increments the counter." ParameterName="amount"
                 Handler="IncrementCounter" />

<p>Count: @count</p>

@code {
    private int count;

    private void ResetCounter() => count = 0;
    private int IncrementCounter(int amount) => count += amount;
}
```

The two tools derive their input schemas and use built-in serialization metadata. Blazor rerenders the owner after either handler runs. The increment tool takes an object such as `{"amount":3}` and returns the new count.

| Approach | Use |
| --- | --- |
| [Simple Razor tools](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md#razor-tools) | Declare parameterless, scalar and DTO tools with typed handlers |
| [Attributed methods](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/source-generator.md) | Generate names, schemas and direct invokers at compile time, with per-tool availability |
| [Advanced Razor and programmatic registration](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md#advanced-razor-registration) | Supply explicit schemas, metadata and handlers, or manage a registration lease |

## Compatibility and tooling

- .NET 10 and .NET 11 runtime targets. The repository builds with SDK 11.
- Interactive Server, Interactive WebAssembly and Interactive Auto. Static prerendering renders the page without touching JavaScript.
- [Supported parameter and return types](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/supported-types.md) include scalar values, nullable inputs, supported collections and DTOs with explicit System.Text.Json metadata.
- [Architecture and lifecycle](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/architecture.md) describe scope ownership, dispatcher behavior and the browser boundary.
- [Security](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/security.md) explains input validation, public errors and application authorization.
- [Benchmarks](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/benchmarks.md) cover local C# operations and registry scope costs.
- [Input and output limits](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md#input-and-output-limits) cover the SignalR message budget and WebAssembly interop.
- [Verification](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/verification.md) records the package, browser and release checks.
- [Known limitations](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/limitations.md) records current restrictions and verification boundaries.

## Samples

Run the samples from the repository root with SDK 11.

```bash
dotnet run --project samples/InteractiveServer
dotnet run --project samples/InteractiveWebAssembly
dotnet run --project samples/InteractiveAuto
```

Use the Workspace and Lifecycle pages to try counter, catalog, shopping cart and async tools. The playground can invoke registered handlers locally, even when WebMCP is unavailable.

## Roadmap

Track revisions to the browser API, expand verified serialization shapes and evaluate declarative form support as the HTML contract matures.

See [Contributing](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/CONTRIBUTING.md) and [MIT license](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/LICENSE).
