# Supported types

| Shape | Mapping |
| --- | --- |
| String and Boolean | JSON string and boolean |
| Integer types through 64 bits, Single, Double and Decimal | JSON number. JavaScript numbers have limited integer precision. |
| Guid, DateTime, DateTimeOffset, DateOnly and TimeOnly | System.Text.Json strings |
| Enums | Defined numeric constants. Flags and custom converters are excluded. |
| Nullable scalars, nullable references | Explicit JSON null is accepted. Method arguments remain required unless a default is provided. |
| One-dimensional arrays, List and IReadOnlyList | JSON arrays. Byte arrays use base64 strings. |
| Simple records and DTOs | Public readable properties, nested shapes, JsonPropertyName, unconditional JsonIgnore and JsonRequired |
| JsonElement | Arbitrary JSON subtree |
| Results | void, TResult, Task, Task<TResult>, ValueTask and ValueTask<TResult> |

Declare explicit source-generated metadata for complex types, collections and enums.

```csharp
[JsonSerializable(typeof(SearchRequest))]
[JsonSerializable(typeof(Product[]))]
internal partial class AppJsonContext : JsonSerializerContext;
```

Apply `[WebMcpJsonContext(typeof(AppJsonContext))]` to the component. Use default context settings and choose DTOs whose public properties can be populated by the default serializer, including positional records. The generator rejects recursive input and output types. Data Annotations belong to application validation and are not emitted as schema constraints.

Generated bindings validate supported JSON shapes and reject unknown or duplicate property names. System.Text.Json enforces numeric ranges and formats on deserialization. Programmatic and Razor handlers with application-authored schemas must enforce domain constraints independently.
