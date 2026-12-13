# Changelog

## 0.1.0-preview.chrome.160.1

- Target Chrome 160 in the preview version and support `waitForToolsUntil` during registration, startup and navigation.
- Add tool titles, generated and explicit output schemas, untrusted content hints and developer tooling annotations.
- Update .NET 10 Blazor dependencies to 10.0.16 to address GHSA-rqwp-67g9-2w53.
- Add scoped, source-generated WebMCP tools for .NET 10 and .NET 11 Blazor.
- Add Razor lifecycle ownership, typed and JSON registration, browser detection and three interactive samples.
- Package the analyzer and browser module in the same NuGet package.
- Close registrations before waiting on circuit cleanup, release retired bridges after in-flight calls end, and propagate immediate browser cancellation.
- Check browser input against the SignalR transport budget and validate numeric bounds in generated bindings.
- Pin Playwright jobs to Ubuntu 24.04 and validate DocFX documentation in pull requests with an opt-in Pages deployment.
