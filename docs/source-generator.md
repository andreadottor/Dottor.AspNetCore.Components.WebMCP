# Source generator

Add `[WebMcpTool]` (short for `[WebMcpToolAttribute]`) to an instance method in a top-level, non-generic partial Blazor component. Mount `WebMcpTools` in the component. The generator adds `IWebMcpComponent`, static descriptors and direct calls with private access. With SDK 11, this works from either Razor `@code` or a partial code-behind class on both runtime targets. Use `DescriptionAttribute` on methods, arguments and supported DTO properties. Implicit names use snake case.

For supported return types the generated descriptor includes `OutputSchema`, unwrapping `Task<T>` and `ValueTask<T>` and preserving nullable results. Use the attribute to supply an explicit schema or descriptive metadata.

```csharp
[WebMcpToolAttribute("inspect_log", Title = "Inspect log", ReadOnlyHint = true,
    Debugging = true, UntrustedContentHint = true)]
[Description("Reads the latest diagnostic message.")]
private string InspectLog() => latestMessage;
```

SDK 10 Razor emits `@code` methods in a separate generator output that the WebMCP generator cannot inspect. A tool declared there can leave `Owner="this"` with CS1503 because the owner interface was never generated. For an SDK 10 build, put attributed methods in a partial `.razor.cs` class and explicitly derive that class from `ComponentBase` or a subclass visible to the C# compilation. Put `[WebMcpJsonContext]` on that partial declaration when supplying complex metadata. The standalone Razor tool components work with SDK 10.

```mermaid
flowchart LR
    A["Razor declarations and C# source"] --> B["Roslyn attributed method provider"]
    B --> C["Analyze signature and JSON metadata"]
    C --> D["Partial class with descriptors and direct handlers"]
    C --> E["Diagnostics"]
```

| Diagnostic | Resolution |
| --- | --- |
| WMCP001 | Give each tool on the component a distinct name. |
| WMCP002 | Use a supported argument type and finite JSON-compatible default. |
| WMCP003 | Use a supported result, void, Task or ValueTask. |
| WMCP004 | Add a meaningful tool description. This is a warning. |
| WMCP005 | Use a non-generic instance method. |
| WMCP006 | Declare the tool in a class derived from `ComponentBase`. |
| WMCP007 | Pass arguments by value. |
| WMCP008 | Add the type to a source-authored JSON context and identify that context on the component. |
| WMCP009 | Use 1–128 ASCII letters, digits, underscores, hyphens or periods. |
| WMCP010 | Use a top-level, non-generic partial class. |
| WMCP011 | Use a supported instance signature and at most one cancellation token. |
| WMCP012 | Use finite defaults and default JSON context settings. |
| WMCP013 | Name a readable instance `bool` property or a parameterless instance `bool` method declared on the tool-owning component. |

## Individual availability

```razor
@using System.ComponentModel
@using Dottor.AspNetCore.Components.WebMCP

<WebMcpTools Owner="this" />
<button @onclick="() => items++">Add item</button>
<output>@items</output>

@code {
    private int items;
    private bool CanCheckout => items > 0;

    [WebMcpTool(EnabledWhen = nameof(CanCheckout))]
    [Description("Clears the cart after checkout.")]
    private void Checkout()
    {
        items = 0;
    }
}
```

The lifecycle child evaluates each predicate after an interactive owner render. Unrelated leases stay registered. When a tool becomes unavailable, new invocations are rejected and active calls can complete unless independently canceled or the owner is disposed. `WebMcpTools.Enabled` still controls the entire group. Use application authorization and business rules in the handler for protected operations.
