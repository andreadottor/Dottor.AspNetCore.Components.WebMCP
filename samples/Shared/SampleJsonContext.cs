using System.ComponentModel;
using System.Text.Json.Serialization;

namespace WebMcp.Samples;

public sealed record SearchRequest([property: Description("Text to find in the product name")] string Query, string? Category);
public sealed record Product(int Id, string Name, string Category, decimal Price);
public sealed record CartChange(int ProductId);
public sealed record CartSummary(int Items, decimal Total);

[JsonSerializable(typeof(SearchRequest))]
[JsonSerializable(typeof(Product))]
[JsonSerializable(typeof(Product[]))]
[JsonSerializable(typeof(CartChange))]
[JsonSerializable(typeof(CartSummary))]
internal sealed partial class SampleJsonContext : JsonSerializerContext;
