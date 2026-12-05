using System.Text.Json.Serialization;
using Dottor.AspNetCore.Components.WebMCP;
using Microsoft.AspNetCore.Components;

namespace PackageConsumer;

internal enum Operation { Add, Multiply }

internal sealed record Operands(int[] Values)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.Always)]
    public string InternalNote { get; init; } = "Internal";
}

public abstract class ToolComponent : ComponentBase, IWebMcpComponent
{
    IReadOnlyList<WebMcpToolBinding> IWebMcpComponent.GetWebMcpTools() => [];
}

internal sealed record Calculation(
    [property: JsonPropertyName("operation")] Operation Operation,
    [property: JsonPropertyName("input")] Operands Input);

[JsonSerializable(typeof(Calculation))]
internal sealed partial class ConsumerJsonContext : JsonSerializerContext;
