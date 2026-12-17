# Getting started

Install the package and call `builder.Services.AddWebMcp()`. Put tool declarations in an interactive component. Register the services in both the server and client projects when prerendering Interactive WebAssembly or Interactive Auto.

## Registration metadata

Set `Title` for a human-readable label. `ReadOnlyHint`, `ConsequentialHint`, `UntrustedContentHint` and `Debugging` default to false. Mark results containing unverified data with `UntrustedContentHint`. Reserve `Debugging` for developer tools. Enforce authorization and confirmation in the application regardless of hints.

Typed Razor tools and typed registry handlers infer an output schema from the result's JSON metadata. The source generator infers one from the method's return type. Actions and methods without a result omit it by default. Set `OutputSchema` to a JSON object string to override inference or describe a manually registered tool. The registry checks the schema's JSON object shape. Consumers remain responsible for validating results against the schema.

```csharp
var descriptor = new WebMcpToolDescriptor("read_note", "Reads a shared note.", "{}", ReadOnlyHint: true)
{
    Title = "Read note",
    OutputSchema = """{"type":"string"}""",
    UntrustedContentHint = true
};
```

See [browser compatibility](browser-compatibility.md#tool-readiness) for the optional startup script.

## Razor tools

```razor
@using Dottor.AspNetCore.Components.WebMCP

<WebMcpAction Name="reset_counter" Description="Resets the counter." Handler="ResetCounter" />
<WebMcpInputTool TInput="int" TResult="int" Name="increment_counter"
                 Description="Increments the counter." ParameterName="amount"
                 ParameterDescription="Amount to add." DefaultValue="1"
                 Handler="IncrementCounter" />

<output>@count</output>

@code {
    private int count;

    private void ResetCounter() => count = 0;
    private int IncrementCounter(int amount) => count += amount;
}
```

`reset_counter` accepts `{}` and returns JSON null. `increment_counter` accepts `{"amount":3}` and returns the new count. Supplying `DefaultValue` makes the named property optional and adds its default to the schema. Without a default, the property is required. `ParameterDescription` is optional.

| Handler return type | Component | Parameter |
| --- | --- | --- |
| `void`, `Task` | `WebMcpAction` | `Handler` |
| `ValueTask` | `WebMcpAction` | `ValueTaskHandler` |
| `TResult` | `WebMcpFunction<TResult>` or `WebMcpInputTool<TInput,TResult>` | `Handler` |
| `Task<TResult>` | `WebMcpFunction<TResult>` or `WebMcpInputTool<TInput,TResult>` | `TaskHandler` |
| `ValueTask<TResult>` | `WebMcpFunction<TResult>` or `WebMcpInputTool<TInput,TResult>` | `ValueTaskHandler` |

Choose one handler parameter. Use a method group on the owning component for automatic rendering. `WebMcpAction.Handler` uses Blazor's `EventCallback`, and the typed delegate components use the delegate target's Blazor event handling when available. Specify `Completed` when a typed handler is on a service or captured by a closure and the owner needs to render. Use `Enabled` to toggle a Razor tool. Use attributed methods or advanced registration when the handler needs a cancellation token.

### DTO inputs and results

Omit `ParameterName` to bind the complete WebMCP input object to your DTO. Supply a source-generated `JsonContext` (or `InputType` and `ResultType`). Use a context that emits serialization metadata for the DTO input. WebMCP exports the input schema from that contract and caches it until the schema settings change.

```razor
@using Dottor.AspNetCore.Components.WebMCP

<WebMcpInputTool TInput="SearchRequest" TResult="Product[]" Name="search_products"
                 Description="Searches products." Handler="SearchProducts"
                 JsonContext="CatalogJsonContext.Default" />

@code {
    private static Product[] SearchProducts(SearchRequest request)
        => [new Product(request.Query)];
}
```

Declare the contract in a C# file in the same namespace as the component.

```csharp
using System.Text.Json.Serialization;

public sealed record SearchRequest([property: JsonRequired] string Query);
public sealed record Product(string Name);

[JsonSerializable(typeof(SearchRequest))]
[JsonSerializable(typeof(Product[]))]
internal partial class CatalogJsonContext : JsonSerializerContext;
```

This tool takes `{"Query":"lamp"}`. JSON property names and member requirements come from the serialization contract. Add application validation inside the handler. See the [validation rules](supported-types.md#validation-by-registration-style).

### Razor compiler limits

A Razor compilation using generic and non-generic `WebMcpTool` components with a shared `Handler` failed with RZ10012. The distinct tags preserve the existing explicit component and its parameter names. A bare method group for a handler with an input failed with CS0411 because the Razor-generated C# call could not infer `TInput`. Supply `TInput` and `TResult` for `WebMcpInputTool`. An inputless synchronous method group can infer `TResult` for `WebMcpFunction`.

## Attributed methods

Use `<WebMcpTools Owner="this" />` in the same interactive component as the attributed methods. With SDK 11, the source generator implements the owner interface for methods in Razor `@code` and partial code-behind, including when targeting .NET 10. See [individual availability and generator diagnostics](source-generator.md#individual-availability).

## Advanced Razor registration

Use `WebMcpTool<TInput,TResult>` to provide an application-authored JSON Schema, explicit metadata and a cancellation-aware handler. The same component accepts an explicit `Completed` callback.

```razor
@using Dottor.AspNetCore.Components.WebMCP

<WebMcpTool TInput="IncrementRequest" TResult="int" Name="increment_counter"
            Description="Increments the counter."
            InputSchema="@Schema" Handler="IncrementAsync"
            InputType="CounterJsonContext.Default.IncrementRequest"
            ResultType="CounterJsonContext.Default.Int32"
            Enabled="true" Completed="OnCompleted" />

<output>@count</output>

@code {
    private const string Schema = """
        {"type":"object","properties":{"amount":{"type":"integer"}},"required":["amount"]}
        """;
    private int count;

    private ValueTask<int> IncrementAsync(IncrementRequest input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult(count += input.Amount);
    }

    private void OnCompleted() { }
}
```

```csharp
using System.Text.Json.Serialization;

public sealed record IncrementRequest([property: JsonRequired, JsonPropertyName("amount")] int Amount);

[JsonSerializable(typeof(IncrementRequest))]
[JsonSerializable(typeof(int))]
internal partial class CounterJsonContext : JsonSerializerContext;
```

The [simplified counter](#razor-tools) uses a named scalar and binds the same operation without an input DTO, schema, JSON context or completion callback.

## Programmatic registration

Invoke browser registration after rendering interactively. Keep the lease until its owner is done using the tool.

Disposing the lease withdraws the tool from local and browser invocation and signals the cancellation tokens of in-flight calls. Handlers should observe those tokens. Native WebMCP registration revocation blocks future calls and uses a separate signal for execution cancellation. When a mounted Razor tool becomes unavailable, calls already admitted can finish. A browser execution abort or disposal of the component or registry can still cancel them.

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
2. Run `dotnet pack src/Dottor.AspNetCore.Components.WebMCP -c Release -o artifacts/packages`, then `tests/verify-package.sh artifacts/packages 0.1.0-preview.chrome.160.1`.
3. Configure NuGet Trusted Publishing for the repository, workflow `release.yml` and GitHub environment `nuget`. Set the environment variable `NUGET_USER` in GitHub as a repository or environment configuration variable containing the NuGet profile name.
4. After release approval, publish a GitHub prerelease tagged `v0.1.0-preview.chrome.160.1`. The workflow verifies the tag against the package version and uses a short-lived NuGet credential to push the package and accompanying symbols.

See the [NuGet Trusted Publishing guide](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) for account policy and first-package setup.
