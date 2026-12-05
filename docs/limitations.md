# Preview limitations

- The browser API is an experimental draft. Earlier navigator-based versions require a different adapter.
- Generic and nested component declarations are unsupported. A derived partial component can declare its own attributed methods. Inherited bindings are not merged automatically.
- Tool owners mount a lifecycle child explicitly. A permanently disconnected document may retain a browser registration until it reloads. Its .NET reference is revoked when the circuit ends. A disconnected cleanup on a retained scope is retried at the next browser registry operation.
- Forms and EditForm integration, streaming, output schemas and cross-origin publication are outside the preview scope.
- JSON support is restricted to the documented shapes and metadata. Application-specific converters, naming policies and recursive graphs are unsupported by generated schemas.
- WebAssembly AOT and Native AOT are different deployment models. This project makes no server Native AOT claim.
- The browser is the final authority on document-wide collisions. A competing component can retry on a subsequent render after the original lease ends.
- The prototype has no renderer-level reconnection hooks. A retained circuit resumes existing registrations. Registration attempts interrupted during disconnect retry on a later owner render. Interrupted cleanup is retried on a later registry operation.
- Blazor's JavaScript invocation infrastructure uses framework runtime metadata. The reflection-free claim covers generated discovery, application JSON metadata and tool invocation. App-wide disabling of reflection serialization is unsuitable for the sample hosts because Blazor itself uses framework JSON defaults.
