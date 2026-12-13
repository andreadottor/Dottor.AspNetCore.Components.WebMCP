using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Components;

namespace PackageConsumer;

internal enum Operation : byte { Add, Multiply }

internal sealed record Operands(
    int[] Values,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Always)] string InternalNote = "Internal");

public abstract class ToolComponent : ComponentBase;

internal sealed record Calculation(
    [property: JsonPropertyName("operation")] Operation Operation,
    [property: JsonPropertyName("input")] Operands Input);

[JsonSerializable(typeof(Operation))]
[JsonSerializable(typeof(Calculation))]
internal sealed partial class ConsumerJsonContext : JsonSerializerContext;
