# Supported types

| Shape | Mapping |
| --- | --- |
| String and Boolean | JSON string and boolean |
| Integer types through 64 bits, Single, Double and Decimal | JSON number. JavaScript numbers have limited integer precision. |
| Guid, DateTime, DateTimeOffset, DateOnly and TimeOnly | System.Text.Json strings |
| Enums | Inputs accept declared numeric constants. Output schemas allow the full range of the underlying integer type. Flags and custom converters are excluded. |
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

For attributed methods, apply `[WebMcpJsonContext(typeof(AppJsonContext))]` to the component. Use default context settings and choose DTOs whose public properties can be populated by the default serializer, including positional records. The generator rejects input properties with no public setter or matching deserialization constructor parameter. The generator rejects recursive input and output types. Data Annotations belong to application validation and are not emitted as schema constraints.

## Validation by registration style

| Style | Validation before the handler |
| --- | --- |
| Source-generated methods | The binding checks the generated shape recursively, including required properties, nullability, closed object members, duplicates and enum values. It deserializes using explicit JSON metadata. |
| Programmatic JSON handler | The registry requires a JSON object and enforces the size limit. The input schema is sent to the browser. The handler validates the application-defined shape and constraints. |
| `WebMcpAction` and `WebMcpFunction` | The binding requires an empty JSON object. |
| `WebMcpInputTool` with `ParameterName` | The binding requires a JSON object with the declared scalar property, unless a default was supplied. It rejects duplicate or unknown members and uses built-in metadata to read the value. |
| `WebMcpInputTool` with a DTO | The binding deserializes the input object with the supplied JSON metadata. The schema exported from the contract describes the input to the browser. Serialization options govern required and unexpected members. |
| Typed programmatic handler and advanced `WebMcpTool` | In addition to the registry checks, the binder deserializes with the supplied `JsonTypeInfo<TInput>`. Its serializer settings and the handler determine how unknown or duplicate members, nulls and required members are handled. The application-authored schema is sent to the browser. |

Attributed integer schemas include the CLR bounds. Local JSON must use integer tokens compatible with System.Text.Json. Decimal points and exponent notation are rejected for integer and enum arguments. Browser input is already a JavaScript object, so duplicate keys and exact 64-bit integers outside JavaScript's safe integer range may be lost before the adapter receives them. Floating-point inputs must deserialize to finite values. System.Text.Json enforces string formats and base64 during binding.

A nullable method argument still needs a value or an explicit default. DTO properties marked `required` or `JsonRequired` must be present even if they accept null. `JsonElement` subtrees are opaque to generated shape validation.

Successful results are serialized with the binding's configured metadata. The registry checks that a JSON value was returned and applies the output size limit. Generated void and non-generic async tools return JSON null.
