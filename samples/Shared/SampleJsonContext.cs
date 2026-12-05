using System.Text.Json.Serialization;

namespace WebMcp.Samples;

public sealed record SearchRequest([property: JsonRequired] string Query, string? Category = null, int Limit = 10);
public sealed record Product(int Id, string Name, string Category, decimal Price);
public sealed record CartSummary(int Items, decimal Total);

[JsonSerializable(typeof(SearchRequest))]
[JsonSerializable(typeof(Product))]
[JsonSerializable(typeof(Product[]))]
[JsonSerializable(typeof(CartSummary))]
internal sealed partial class SampleJsonContext : JsonSerializerContext;
