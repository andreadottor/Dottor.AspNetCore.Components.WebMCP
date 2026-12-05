# Browser compatibility

The adapter targets the [4 December 2026 WebMCP draft](https://webmachinelearning.github.io/webmcp/) and uses `document.modelContext.registerTool`. Chrome moved the API to `document` after the original navigator-based preview. Modern Chromium handles unregistration through the registration signal and cancellation through a separate execution signal. See the [Chrome API changelog](https://developer.chrome.com/docs/ai/webmcp/updates).

The browser must expose the registration API in the page's secure context. Chrome documents the local flag `chrome://flags/#enable-webmcp-testing`. The native Playwright test also needs the modern document API and tool execution methods. Presence of the API does not indicate the presence of an agent.

The declarative browser API exposes HTML forms using attributes such as `toolname` and `tooldescription`. There is no EditForm integration in this preview. Form submit handling and declarative completion are evolving independently of the imperative API. See [Chrome declarative forms](https://developer.chrome.com/docs/ai/webmcp/declarative-api).

The [test suite](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/tree/main/tests/Integration.Tests) distinguishes browser simulations from native execution. The simulation exercises the real adapter with a controlled registration API. The native test requires a modern Chromium executable and a running local sample.

```bash
WEBMCP_TEST_URL=http://127.0.0.1:5080 WEBMCP_CHROMIUM=/path/to/chrome WEBMCP_NATIVE=1 \
  xvfb-run -a dotnet test tests/Integration.Tests -f net11.0
```

For automated browser runs the test harness enables the `WebMCP` and `WebMCPTesting` Blink runtime features. Chromium describes the runtime flags in its [feature definitions](https://chromium.googlesource.com/codesearch/chromium/src/+/b2aa7952753ddf4450fb620279e4d348106886bd/third_party/blink/renderer/platform/runtime_enabled_features.json5).
