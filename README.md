# Dottor.AspNetCore.Components.WebMCP

**Make your Blazor applications AI-agent ready.**

WebMCP integration for Blazor, enabling AI agents to interact with web applications through strongly typed, source-generated tools. Designed for performance, trimming, and AOT compatibility.

[![CI](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/workflows/ci.yml/badge.svg)](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/workflows/ci.yml)
[![Package target](https://img.shields.io/badge/package-NuGet-004880)](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md)
[![MIT license](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/LICENSE)

## Overview

WebMCP lets the active browser document expose named tools with JSON input schemas to agents. Blazor tools can read or mutate the same component state the user sees. A source generator emits descriptors, schemas and direct invokers at build time. Registration follows interactive rendering and component disposal. The library uses the page's browser API through a static JavaScript module. It needs no MCP server, tool endpoints or MCP transport.

**Experimental browser API.** The library targets the 4 December 2026 WebMCP draft. API availability alone does not establish that an agent is connected. See [browser compatibility](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/browser-compatibility.md).

## Installation

The preview package can be built locally with `dotnet pack src/Dottor.AspNetCore.Components.WebMCP -c Release -o artifacts/packages`. Use the following command once the preview is available from a feed.

```bash
dotnet add package Dottor.AspNetCore.Components.WebMCP --version 0.1.0-preview.1
```

Add `builder.Services.AddWebMcp();` to your app. Interactive WebAssembly and Auto apps that prerender must register the services in both server and client projects.

## Quick start

```razor
@page "/counter"
@using System.ComponentModel
@using Dottor.AspNetCore.Components.WebMCP
@implements IWebMcpComponent
@rendermode @(Microsoft.AspNetCore.Components.Web.RenderMode.InteractiveServer)

<WebMcpTools Owner="this" />

<p>Count: @count</p>
<button @onclick="() => Increment(1)">Increment</button>

@code {
    private int count;

    [WebMcpTool("increment_counter")]
    [Description("Increments the current counter.")]
    private int Increment([Description("Amount to add")] int amount = 1)
        => count = checked(count + amount);
}
```

The generated binding dispatches to the renderer and requests a fresh render after execution. Keep `WebMcpTools` inside the same interactive subtree as its owner.

| Approach | Use |
| --- | --- |
| [Attributed methods](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/source-generator.md) | Generate names, JSON schemas and bindings for methods in Razor or partial code-behind |
| [Razor component](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md#razor-tool) | Declare an explicit typed delegate and toggle availability with `Enabled` |
| [Programmatic registration](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/docs/getting-started.md#programmatic-registration) | Register a JSON or typed handler and own the returned asynchronous lease |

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
