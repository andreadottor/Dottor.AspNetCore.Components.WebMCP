# Implementation plan

## Baseline and sources

The repository starts with a README, MIT license and Git ignore rules. SDKs 10.0.404 and 11.0.100 are installed. SDK 11 is the primary toolchain.

Target the Chrome 160 API described by the [WebMCP Draft Community Group Report](https://webmachinelearning.github.io/webmcp/) and track changes in its [source repository](https://github.com/webmachinelearning/webmcp). [Chrome API updates](https://developer.chrome.com/docs/ai/webmcp/updates) document the transition to document-scoped registration and separate registration and execution signals. Resolve successful callbacks with JSON-compatible values and reject execution errors. Keep registration in the adapter module and early startup signaling in the optional head script. Review [Chrome declarative forms](https://developer.chrome.com/docs/ai/webmcp/declarative-api) separately from the Razor registration API.

[ASP.NET Core #65981](https://github.com/dotnet/aspnetcore/issues/65981) tracks first-class guidance in the backlog. [Blazor.WebMCP](https://github.com/kristofferstrube/blazor.webmcp) is an existing browser API wrapper with explicit registration and ownership. This project adds compiled bindings, component dispatch and ownership through the renderer. Consult [Roslyn](https://github.com/dotnet/roslyn) and the [Blazor lifecycle documentation](https://learn.microsoft.com/aspnet/core/blazor/components/lifecycle) for compiler and renderer boundaries.

## Milestones

1. Verify Razor and System.Text.Json generator visibility using compiler probes.
2. Build the scope-owned browser adapter and programmatic registry, then tie registration to an interactive child component.
3. Generate descriptors, schemas, typed invokers and diagnostics from attributed partial component code-behind.
4. Add Razor registration and support indicators, then exercise the shared registry in the sample apps.
5. Verify cancellation, error handling, isolation, package contents, consumer installation, trimming and WebAssembly AOT.
6. Add benchmark measurements, architecture notes and CI. Review Release outputs and record outstanding verification.

Run a Release build and the relevant checks as each milestone lands. Keep browser-native and simulated evidence distinct.

## Razor probe

A Release build with SDK 11.0.100 emitted partial implementations from both a private method in `Example.razor` and a private method in `Example.razor.cs`. The Razor compiler emits a declaration source as well as the render implementation. Use an explicit child component as the lifecycle owner so the generated partial can leave user overrides and disposal methods untouched. Repeat the compiler check in the samples.

## Serialization probe

An SDK 11 Release build intentionally emitted a JsonSerializerContext from another ordinary generator. The compiler reported missing abstract JsonSerializerContext members (CS0534), confirming that the serializer generator did not implement the peer-generated context in this configuration. The runtime therefore builds its scalar context from source, and consumers supply their own context for composite types.

The tests exercise generated invokers with reflection serialization disabled. The Blazor hosts retain framework defaults because circuit setup and prerender marker serialization depend on the framework's own JSON metadata resolution.

## Milestone results

| Milestone | Evidence |
| --- | --- |
| Specification review and Razor POC | Draft and browser sources above. Standalone Razor and peer-generator compiler probes executed. |
| Registry, programmatic registration and lifecycle | Implemented and exercised with concurrent, scoped and browser tests. |
| Tools, JSON schema, serialization and diagnostics | Implemented and exercised by Roslyn, runtime and independent package consumer checks. |
| Components, samples, safety and errors | All three interactive hosts tested on both targets, with Chrome native and simulated coverage. |
| Trimming and WebAssembly AOT | Both published outputs loaded and passed browser tests. |
| Benchmarks and packaging | BenchmarkDotNet tests executed, package and symbols verified, independent consumer executed. |
| Docs, CI and final review | Documentation and workflows authored. See the [verification report](verification.md) for executed checks and remaining limits. |
