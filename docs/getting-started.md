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

See the [catalog sample](../samples/Shared/Catalog.razor) for the corresponding handler and metadata.

## Programmatic registration

Invoke browser registration after rendering interactively. Keep the lease until its owner is done using the tool.

```csharp
await using var lease = await registry.RegisterToolAsync(
    new WebMcpToolDescriptor("ping", "Checks whether the app is responding.", """{"type":"object"}"""),
    static (_, _) => ValueTask.FromResult(
        JsonSerializer.SerializeToElement("pong", AppJsonContext.Default.String)));
```

Use the generic overload with `JsonTypeInfo<TInput>` and `JsonTypeInfo<TResult>` to bind a typed handler. Use `IsSupportedAsync()` after the interactive render when checking availability in code. The Razor `WebMcpSupported` component exposes `Loading`, `Supported` and `NotSupported` fragments.

## Release the preview

1. Build on a clean checkout and run CI for .NET 10 and .NET 11.
2. Run `dotnet pack src/Dottor.AspNetCore.Components.WebMCP -c Release -o artifacts/packages`, then `tests/verify-package.sh artifacts/packages 0.1.0-preview.1`.
3. Configure NuGet Trusted Publishing for the repository, workflow `release.yml` and GitHub environment `nuget`. Set the environment variable `NUGET_USER` in GitHub as a repository or environment configuration variable containing the NuGet profile name.
4. After release approval, publish a GitHub prerelease tagged `v0.1.0-preview.1`. The workflow verifies the tag against the package version and uses a short-lived NuGet credential to push the package and accompanying symbols.

See the [NuGet Trusted Publishing guide](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) for account policy and first-package setup.
