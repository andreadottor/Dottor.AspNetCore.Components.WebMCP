# Getting started

Install the single package and call `builder.Services.AddWebMcp()`. Mount `WebMcpTools Owner="this"` in the same interactive component that implements `IWebMcpComponent`. Attribute methods explicitly and add descriptions. Run the server project for hosted WebAssembly and Auto. Register services in the client project as well as the server whenever prerendering is enabled.

## Razor tool

Use explicit JSON metadata and an input schema with a typed delegate. Use `Completed` to rerender state owned by the parent through Blazor's normal event handling.

```razor
<WebMcpTool TInput="CartChange" TResult="CartSummary"
            Name="remove_product"
            Description="Removes an item from the cart."
            InputSchema="@RemoveSchema"
            Handler="RemoveProduct"
            InputType="SampleJsonContext.Default.CartChange"
            ResultType="SampleJsonContext.Default.CartSummary"
            Enabled="@CanRemove"
            Completed="@OnCartChanged" />
```

See the [catalog sample](https://github.com/andreadottor/Dottor.AspNetCore.Components.WebMCP/blob/main/samples/Shared/Catalog.razor) for the corresponding handler and metadata.

For no-input tools, mark a parameterless method with `[WebMcpTool]`. A single scalar method parameter maps to one named property in the input object. Both cases use the generated schema and built-in JSON metadata. The explicit Razor component accepts object input with application-provided schema and metadata.

`WebMcpTools.Enabled` controls the entire generated tool set. For independent control, place tool groups in separate owning components or retain individual leases through programmatic registration.

## Programmatic registration

Invoke browser registration after rendering interactively. Keep the lease until its owner is done using the tool.

```csharp
await using var lease = await registry.RegisterToolAsync(
    new WebMcpToolDescriptor("ping", "Checks whether the app is responding.", """{"type":"object"}"""),
    static (_, _) => ValueTask.FromResult(
        JsonSerializer.SerializeToElement("pong", AppJsonContext.Default.String)));
```

Use the generic overload with `JsonTypeInfo<TInput>` and `JsonTypeInfo<TResult>` to bind a typed handler. Use `IsSupportedAsync()` after the interactive render when checking availability in code. The Razor `WebMcpSupported` component exposes `Loading`, `Supported` and `NotSupported` fragments.

## Input and output limits

The registry accepts up to 32 KiB of input JSON and 256 KiB of result JSON, measured in UTF-8 bytes. The browser checks the input before sending it. The registry checks results after the handler has produced them. Use bounded results to limit allocation as well as payload size.

Interactive Server sends browser arguments through a Blazor SignalR hub. Its default `MaximumReceiveMessageSize` is 32 KiB for the whole incoming message. JSON escaping, invocation identifiers and the MessagePack hub envelope take part of that budget. The browser adapter measures the serialized argument array and reserves 2 KiB for the envelope, so the usable JSON size varies with the payload. A host configured below the default may reject smaller messages first. Raising the hub limit leaves the library's cap in place.

Interactive WebAssembly uses in-process interop and applies the raw JSON cap without the SignalR budget. Interactive Auto uses the limit for the runtime hosting the component. Local calls to `IWebMcpRegistry.InvokeAsync` bypass the WebMCP browser bridge, but the application transport used to obtain that input can impose its own limit.

The preview uses fixed limits. A configurable budget would need to coordinate the browser guard and the application's SignalR configuration. See the [Blazor SignalR guidance](https://learn.microsoft.com/aspnet/core/blazor/fundamentals/signalr?view=aspnetcore-10.0#maximum-receive-message-size).

## Release the preview

1. Build on a clean checkout and run CI for .NET 10 and .NET 11.
2. Run `dotnet pack src/Dottor.AspNetCore.Components.WebMCP -c Release -o artifacts/packages`, then `tests/verify-package.sh artifacts/packages 0.1.0-preview.1`.
3. Configure NuGet Trusted Publishing for the repository, workflow `release.yml` and GitHub environment `nuget`. Set the environment variable `NUGET_USER` in GitHub as a repository or environment configuration variable containing the NuGet profile name.
4. After release approval, publish a GitHub prerelease tagged `v0.1.0-preview.1`. The workflow verifies the tag against the package version and uses a short-lived NuGet credential to push the package and accompanying symbols.

See the [NuGet Trusted Publishing guide](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) for account policy and first-package setup.
