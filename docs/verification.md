# Preview verification

## Implementation

Version 0.1.0-preview.1 packages the Razor class library, JavaScript adapter and netstandard2.0 Roslyn generator together. The library targets .NET 10 and .NET 11. The source generator locates explicitly attributed methods, reports WMCP diagnostics, emits input schemas and generates direct calls on partial Blazor components. Its generated invokers run through the Blazor dispatcher and use explicit System.Text.Json metadata.

Public entry points include `AddWebMcp()`, `IWebMcpRegistry`, `WebMcpToolDescriptor`, `WebMcpHandler`, `[WebMcpToolAttribute]`, `[WebMcpJsonContext]`, `IWebMcpComponent`, `WebMcpTools`, `WebMcpTool<TInput,TResult>` and `WebMcpSupported`. Register explicitly and retain the returned async lease for programmatic ownership. The component integrations own their own leases. See the [API examples](getting-started.md), [architecture](architecture.md) and [architectural decisions](adr/).

The shared samples exercise a counter, product catalog, cart, asynchronous work, dynamic component mounting and a local development playground. Run each host with `dotnet run --project samples/InteractiveServer`, `dotnet run --project samples/InteractiveWebAssembly` or `dotnet run --project samples/InteractiveAuto`.

## Verification environment and scope

- Ubuntu 26.04, .NET SDK 11.0.100, .NET runtimes 10.0.15 and 11.0.0.
- Chrome for Testing 159.0.8154.6, Chromium sandbox enabled. Browser tests exercise real Blazor interop through a controlled simulated API, without the API, and through the native document API.
- The package archive was inspected for both target frameworks, XML docs, analyzer DLL, JS asset, package dependencies and symbol PDBs. An independent Razor consumer restored from the local feed and executed generated private methods with reflection-based JSON serialization disabled on both targets.
- Build, TRX, Cobertura and mobile screenshots are under `artifacts/verification`. The package and symbols are in `artifacts/packages`.

| Requirement | Evidence |
| --- | --- |
| Unsupported browser, local invocation and repeated lease disposal | `UnsupportedBrowserStillExecutesLocalToolsAndDisposalRevokesThem` |
| Duplicate registration, concurrency and scope isolation | `ConcurrentDuplicateRegistrationHasOneOwnerPerScope` |
| Removal cancels active local work | `RemovingToolCancelsInFlightLocalInvocation` |
| Sanitized invalid input and application errors | `InvalidInputAndApplicationErrorAreSanitized` |
| Private and public binding, async result, optional/default and nullable arguments, cancellation | `GeneratedPartialCompilesAndExecutesPrivateAsyncAndPublicNullableBindings` |
| Deterministic outputs after unrelated changes | `RepeatedRunCachesAttributedSyntaxAndProducesIdenticalSources` |
| Duplicate declarations, missing metadata and unsupported signatures | `ReportsBothDuplicateDeclarationsAndMissingMetadata`, `ReportsUnsupportedSignaturesAtTheirSourceLocation` |
| Razor and code-behind, composite inputs, renamed DTO members, enum and array binding | `tests/verify-package.sh` and `BrowserInteropUpdatesUiValidatesArgumentsAndRevokesToolsOnNavigation` |
| Conditional membership, navigation, cancellation and renderer updates | `BrowserInteropUpdatesUiValidatesArgumentsAndRevokesToolsOnNavigation` |
| Missing browser API, local playground and mobile layout | `UnsupportedBrowserKeepsTheLocalPlaygroundAndMobileLayoutWorking` |
| Native tool registration and execution | `DocumentModelContextExecutesTheRegisteredNativeTool` |

## Results

| Check | Result |
| --- | --- |
| Release solution build with SDK 11 | Passed with zero warnings and errors. Sample builds also passed when targeting net10.0. |
| Runtime and generator tests | 4 runtime and 11 generator tests passed on each framework. Cobertura reports were generated. |
| Browser suites by render mode | 3 tests per host on both target frameworks. In total, 12 simulated or unsupported-browser cases and 6 native API cases passed. |
| Trimmed WebAssembly publish | Successful with no trimming warnings. All 3 browser tests passed against the published app. |
| WebAssembly AOT publish | Successfully compiled and linked using wasm-tools in a temporary SDK installation. All 3 browser tests passed against the AOT output. No IL2026 or IL3050 warnings were reported by these publishes. |
| NuGet package | Local archive verified and installed in a fresh consumer. The final package is 87,897 bytes and the symbol package is 90,785 bytes. |
| BenchmarkDotNet | Both invocation measurements completed. All 13 benchmark scenarios also completed in a Dry job. |

The browser automation exercises the native WebMCP API from the document. An external AI agent and server Native AOT were outside the verification scope.

## Release and limits

The [release instructions](getting-started.md#release-the-preview) describe the GitHub prerelease and NuGet Trusted Publishing configuration. CI, release and optional native/AOT workflows were checked with actionlint locally. They have not run remotely. The NuGet package was generated locally.

The [preview limits](limitations.md) cover declarative HTML/EditForm, recursive and unsupported JSON shapes, inheritance, reconnect edge cases and the scope of AOT support. The [benchmarks](benchmarks.md) report measured workloads and their limits.
