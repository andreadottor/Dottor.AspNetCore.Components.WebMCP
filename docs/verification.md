# Preview verification

## CI failure and correction

All five GitHub Actions runs before this review failed during Chromium installation on both framework jobs. Restore, build and the unit/generator test step completed. The runner image reported Ubuntu 26.04.1 and the Playwright installer rejected `ubuntu26.04-x64`. Browser tests and NuGet verification were skipped. See [the latest push run](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/runs/47576970709) and [the latest pull request run](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/runs/47576881375).

On Ubuntu 24.04, [the first PR run](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/actions/runs/47579912829) installed Chromium, but its executable could not start with the sandbox enabled. The browser jobs use Chrome Stable at the system path covered by [Ubuntu’s AppArmor profile](https://chromium.googlesource.com/chromium/src/+/main/docs/security/apparmor-userns-restrictions.md). The CI, browser publish, documentation and NuGet release workflows passed actionlint. Both CI test loops were exercised under GitHub Actions' explicit `bash --noprofile --norc -eo pipefail` shell with the first test command forced to return 37. Each loop exited with 37 before reaching a second iteration. The documentation workflow passed in the first PR run.

## Preview-readiness baseline

The Release build used SDK 11.0.100 with .NET 10.0.15 and 11.0.0 runtimes on Ubuntu 26.04. The browser runs used Chrome for Testing 159.0.8154.6 with Chromium sandboxing enabled.

| Check | Result |
| --- | --- |
| Release solution build | Both sample targets built with zero warnings and errors. |
| Runtime and generator suites | 18 runtime tests and 13 generator tests passed per framework, with zero failures or skips. TRX and Cobertura files were generated. |
| Browser matrix | Interactive Server, WebAssembly and Auto on both targets. Twelve simulated or unsupported-browser cases and six native WebMCP cases passed. |
| WebAssembly trimming and AOT | Both .NET 11 publishes succeeded. The AOT build compiled 41 assemblies. The linker reported no trim or AOT warnings, and all three browser cases passed against each published app. |
| Package and symbols | Inspected the local `.nupkg` and `.snupkg` for both TFMs, XML documentation, analyzer, JavaScript static asset, dependencies and symbols. A fresh Razor consumer restored the package from the local feed and executed generated tools on both targets with reflection-based JSON serialization disabled. |
| Documentation | DocFX metadata and site build passed with warnings treated as errors. The modern site includes the Razor components and their XML comments. |

Local logs and package files are in `artifacts/preview-recheck`. Run the following Release checks for each target, with `framework` set to `net10.0` or `net11.0`. Set `WEBMCP_TEST_URL`, `WEBMCP_CHROMIUM` and `WEBMCP_NATIVE=1` for the browser suite. Use `WEBMCP_TEST_SERVER=1` for the Server and fresh Auto hosts to exercise reconnection and the SignalR budget.

```bash
dotnet build -c Release -p:SampleFramework="$framework"
dotnet test tests/Runtime.Tests -c Release -f "$framework" --no-build --collect 'XPlat Code Coverage'
dotnet test tests/Generators.Tests -c Release -f "$framework" --no-build --collect 'XPlat Code Coverage'
xvfb-run -a dotnet test tests/Integration.Tests -c Release -f "$framework" --no-build
dotnet pack src/Dottor.AspNetCore.Components.WebMCP -c Release --no-build -o artifacts/packages
tests/verify-package.sh artifacts/packages
```

## Regression coverage and limits

- Runtime tests exercise overlapping registrations across DI scopes, immediate cancellation, disposal while browser cleanup is blocked, disposal of active and retired registrations, cleanup after disconnection and repeated registration/removal. A retired registration retains its browser reference only while an admitted invocation can still use it. Explicit disposal releases the reference even if the handler ignores cancellation.
- Browser tests keep two isolated contexts with different state and close the WebSocket to verify reconnection to a retained circuit in Server and Auto. A permanent disconnect may leave a stale browser entry until reload. An abort sent during a disconnect may fail to reach the running handler.
- Boundary cases cover exactly 32 KiB of input and 256 KiB of output in UTF-8, an over-limit value, an escaped payload that fits the default SignalR budget, and one that exceeds it. See [transport limits](getting-started.md#input-and-output-limits).
- Generated bindings test missing, null, duplicate and out-of-range values. The package consumer checks nested DTO and array validation, numeric enums and short-form `[WebMcpTool]` attributes in Razor. See [validation by registration style](supported-types.md#validation-by-registration-style).
- The [WebMCP draft](https://webmachinelearning.github.io/webmcp/) defines document registration, removal by registration signal, and cancellation by a separate execution signal. Chromium's native tests cover discovery, a read-only annotation, execution, the result, cancellation that reaches the .NET handler, removal and rejection of an old tool handle. Simulated tests also cover cancellation immediately after dispatch. No external AI agent was used, and server Native AOT is outside the preview scope.

The Razor developer experience changes extend the installed package consumer to compile and execute all six parameterless return shapes, named scalar inputs with defaults, DTO contracts and the advanced Razor component. The consumer checks rendered output, registration counts and removal after unmount. The browser suite verifies automatic updates and that cart availability changes preserve unrelated registrations. The runtime suite checks that an active invocation can finish after retirement and that disposing the owner cancels retired invocations.

GitHub Pages is opt-in through the Documentation workflow on `main`. No package, GitHub release or Pages deployment was published during this review.
