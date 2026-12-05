# Architecture

```mermaid
flowchart LR
    A["Generated bindings"] --> R["Scoped IWebMcpRegistry"]
    B["Razor delegate"] --> R
    C["Programmatic handler"] --> R
    R <--> M["ES module"]
    M <--> W["document.modelContext"]
```

```mermaid
sequenceDiagram
    participant C as Lifecycle child
    participant R as Scoped registry
    participant J as Browser module
    C->>R: Register after interactive render
    R->>J: Register descriptor and lease ID
    J->>J: Own registration AbortController
    R-->>C: Async lease
    C->>R: Dispose lease
    R->>J: Abort registration
```

```mermaid
sequenceDiagram
    participant A as Agent harness
    participant J as Browser adapter
    participant R as Registry registration
    participant C as Blazor dispatcher
    A->>J: Execute tool with arguments and signal
    J->>R: Invoke bridge using JSON string
    R->>C: Validate and bind, dispatch direct call
    C-->>R: Request render and return result
    R-->>J: JSON or sanitized failure
    J-->>A: Resolve value or reject execution
```

```mermaid
stateDiagram-v2
    [*] --> Prerender
    Prerender --> Interactive
    Interactive --> Registered: Enabled and after render
    Registered --> Interactive: Disabled
    Registered --> Disposed: Unmount
    Interactive --> Disposed: Unmount
```

Interactive Server uses circuit scope and Interactive WebAssembly uses the client service scope. The browser has its own document-wide name space. Collisions use first registrar wins. An unsupported browser can still use the local registry for explicit demo invocation. Closing a lease invalidates the bridge and signals active calls. Updating metadata or disabling a tool on a mounted owner retires the registration gracefully so a tool can return the result that caused its own availability to change. Browser registration and invocation use different abort signals.

Generated calls execute through the renderer's dispatcher. Blazor can interleave continuations after an incomplete await. Maintain invariants across those awaits as with an event callback. The library places no global queue around handler execution.
