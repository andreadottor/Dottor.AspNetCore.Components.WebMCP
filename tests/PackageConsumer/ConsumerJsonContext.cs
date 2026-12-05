using System.Text.Json.Serialization;

namespace PackageConsumer;

internal enum Operation { Add, Multiply }

internal sealed record Operands(int[] Values);

internal sealed record Calculation(
    [property: JsonPropertyName("operation")] Operation Operation,
    [property: JsonPropertyName("input")] Operands Input);

[JsonSerializable(typeof(Calculation))]
internal sealed partial class ConsumerJsonContext : JsonSerializerContext;
