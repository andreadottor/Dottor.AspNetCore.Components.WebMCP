# Preview limitations

- The browser API is an experimental draft. Earlier navigator-based versions require a different adapter.
- Attributed tools require a top-level, non-generic partial component. A derived partial component can declare its own attributed methods. Inherited bindings are not merged automatically.
- Owners of attributed tools mount `WebMcpTools` explicitly. A permanently disconnected document may retain a browser registration until it reloads. Its .NET reference is revoked when the circuit ends.
- Forms and EditForm integration, streaming, output schemas and cross-origin publication are outside the preview scope.
- Attributed schemas support a defined set of JSON shapes with default serialization settings. Razor DTO schemas use the .NET JSON Schema exporter and require source-generated metadata for an object contract. Use an explicit schema when the exporter cannot represent the contract you want to advertise.
- WebAssembly AOT and Native AOT are different deployment models. This project makes no server Native AOT claim.
- The browser is the final authority on document-wide collisions. A competing component can retry on a subsequent render after the original lease ends.
- A retained circuit resumes existing registrations. Registration attempts interrupted during disconnect retry on a later owner render. Interrupted removal is retried on a later registry operation or registry disposal. Cancellation sent while the browser is disconnected may fail to reach the handler.
- Blazor's JavaScript invocation infrastructure uses framework runtime metadata. The reflection-free claim covers generated discovery, application JSON metadata and tool invocation. App-wide disabling of reflection serialization is unsuitable for the sample hosts because Blazor itself uses framework JSON defaults.
