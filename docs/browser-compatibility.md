# Browser compatibility

The adapter targets the Chrome 160 implementation of the [WebMCP draft](https://webmachinelearning.github.io/webmcp/) and uses `document.modelContext.registerTool`. Chrome moved the API to `document` after the original navigator-based preview. Modern Chromium handles unregistration through the registration signal and cancellation through a separate execution signal. See the [Chrome API changelog](https://developer.chrome.com/docs/ai/webmcp/updates).

The browser must expose the registration API in the page's secure context. Chrome documents the local flag `chrome://flags/#enable-webmcp-testing`. The native Playwright test also needs the modern document API and tool execution methods. Presence of the API does not indicate the presence of an agent.

The declarative browser API exposes HTML forms using attributes such as `toolname` and `tooldescription`. There is no EditForm integration in this preview. Form submit handling and declarative completion are evolving independently of the imperative API. See [Chrome declarative forms](https://developer.chrome.com/docs/ai/webmcp/declarative-api).

## Tool readiness

The adapter calls `document.modelContext.waitForToolsUntil` when available. It groups overlapping Razor registrations from the same registry, including tools registered sequentially by a single owner. The promise settles after overlapping updates finish, including failed registrations and removals from the previous route. A navigation that joins an active batch waits on the same promise. Direct registrations outside an update each get their own promise. Older implementations continue to use `registerTool`.

For earlier discovery on pages with tools, add the following script after `<base>` in the host document's `<head>`. Keep the script synchronous so it runs before the first interactive render.

```html
<script src="_content/Dottor.AspNetCore.Components.WebMCP/webmcp-ready.js"></script>
```

The script waits for the first registration batch on startup and on same-document path changes reported by the Navigation API. A ten-second timeout bounds the wait if startup fails, the circuit disconnects or a route has no tools. The browser may apply its own timeout. For data loaded later in a separate render, call `document.modelContext?.waitForToolsUntil?.(loadingPromise)` when loading starts and include registration in that promise. Registration alone cannot predict future work.

## Browser verification

Chrome 160 returns live `Tool` objects. Keep the original handle for `executeTool`, read properties such as `source` explicitly and allow absent metadata to be null. The native test checks the Chrome 160 interface on supporting versions. The simulated tests delay or reject a registration and inspect the first snapshot on startup and after navigation.

The [test suite](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/tree/main/tests/Integration.Tests) distinguishes browser simulations from native execution. The simulation exercises the real adapter with a controlled registration API. The native test requires a modern Chromium executable and a running local sample.

```bash
WEBMCP_TEST_URL=http://127.0.0.1:5080 WEBMCP_CHROMIUM=/path/to/chrome WEBMCP_NATIVE=1 \
  xvfb-run -a dotnet test tests/Integration.Tests -f net11.0
```

For automated browser runs the test harness enables the `WebMCP` and `WebMCPTesting` Blink runtime features. Chromium describes the runtime flags in its [feature definitions](https://chromium.googlesource.com/codesearch/chromium/src/+/b2aa7952753ddf4450fb620279e4d348106886bd/third_party/blink/renderer/platform/runtime_enabled_features.json5).
