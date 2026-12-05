# Source generator

Add `[WebMcpTool]` (short for `[WebMcpToolAttribute]`) to an instance method in a top-level, non-generic partial Blazor component. The component implements `IWebMcpComponent` and mounts `WebMcpTools`. The generator emits the interface implementation, static descriptors and direct calls with private access. Use `DescriptionAttribute` on methods, arguments and supported DTO properties. Implicit names use snake case.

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
| WMCP006 | Implement the interface on a Blazor component and mount the lifecycle child. |
| WMCP007 | Pass arguments by value. |
| WMCP008 | Add the type to a source-authored JSON context and identify that context on the component. |
| WMCP009 | Use 1–128 ASCII letters, digits, underscores, hyphens or periods. |
| WMCP010 | Use a top-level, non-generic partial class. |
| WMCP011 | Use a supported instance signature and at most one cancellation token. |
| WMCP012 | Use finite defaults and default JSON context settings. |
