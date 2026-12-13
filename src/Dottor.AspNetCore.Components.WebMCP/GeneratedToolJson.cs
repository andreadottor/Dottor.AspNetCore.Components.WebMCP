using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Dottor.AspNetCore.Components.WebMCP;

/// <summary>
/// JSON operations used by generated invokers.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedToolJson
{
    /// <summary>
    /// Gets the JSON null value for a tool without a return value.
    /// </summary>
    public static JsonElement Null { get; } = JsonSerializer.SerializeToElement<object?>(null, BuiltInJsonContext.Default.Object);

    /// <summary>
    /// Gets explicit metadata from a source-generated context.
    /// </summary>
    public static JsonTypeInfo<T> Metadata<T>(JsonSerializerContext context) =>
        context.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
        ?? throw new InvalidOperationException("The tool JSON context does not contain the required metadata.");

    /// <summary>
    /// Gets metadata for a supported scalar.
    /// </summary>
    public static JsonTypeInfo<T> Scalar<T>() => Metadata<T>(BuiltInJsonContext.Default);

    private static readonly ConditionalWeakTable<JsonTypeInfo, string> ResultSchemas = new();

    internal static string ResultSchema(JsonTypeInfo metadata) =>
        ResultSchemas.GetValue(metadata, static type =>
            type.GetJsonSchemaAsNode() is JsonObject schema ? schema.ToJsonString() : "{}");

    internal static JsonTypeInfo<T> Resolve<T>(JsonTypeInfo<T>? metadata, JsonSerializerContext? context) =>
        metadata ?? context?.GetTypeInfo(typeof(T)) as JsonTypeInfo<T> ?? Scalar<T>();

    /// <summary>
    /// Reads one argument using explicit metadata and nullability.
    /// </summary>
    public static T Read<T>(JsonElement input, JsonTypeInfo<T> metadata, bool acceptsNull)
    {
        if (!acceptsNull && input.ValueKind == JsonValueKind.Null)
            throw new WebMcpInputException();
        return input.Deserialize(metadata)!;
    }

    /// <summary>
    /// Checks the shape of an input against a schema emitted by the generator.
    /// </summary>
    public static void Validate(JsonElement input, JsonElement schema)
    {
        if (!Matches(input, schema))
            throw new WebMcpInputException();
    }

    private static bool Matches(JsonElement input, JsonElement schema)
    {
        if (schema.TryGetProperty("anyOf", out var alternatives))
        {
            foreach (var alternative in alternatives.EnumerateArray())
                if (Matches(input, alternative))
                    return true;
            return false;
        }

        if (schema.TryGetProperty("enum", out var choices))
        {
            if (!TryReadInteger(input, out _))
                return false;
            foreach (var choice in choices.EnumerateArray())
                if (JsonElement.DeepEquals(input, choice))
                    return true;
            return false;
        }

        if (!schema.TryGetProperty("type", out var type))
            return true;

        switch (type.GetString())
        {
            case "object":
                if (input.ValueKind != JsonValueKind.Object)
                    return false;

                var properties = schema.GetProperty("properties");
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in input.EnumerateObject())
                    if (!names.Add(property.Name) || !properties.TryGetProperty(property.Name, out var shape) ||
                        !Matches(property.Value, shape))
                        return false;

                foreach (var required in schema.GetProperty("required").EnumerateArray())
                    if (!input.TryGetProperty(required.GetString()!, out _))
                        return false;
                return true;
            case "array":
                if (input.ValueKind != JsonValueKind.Array)
                    return false;

                var items = schema.GetProperty("items");
                foreach (var element in input.EnumerateArray())
                    if (!Matches(element, items))
                        return false;
                return true;
            case "string":
                return input.ValueKind == JsonValueKind.String;
            case "integer":
                return TryReadInteger(input, out var integer) &&
                    (!schema.TryGetProperty("minimum", out var minimum) || integer >= minimum.GetDecimal()) &&
                    (!schema.TryGetProperty("maximum", out var maximum) || integer <= maximum.GetDecimal());
            case "number":
                return input.ValueKind == JsonValueKind.Number &&
                    (!schema.TryGetProperty("format", out var format) || (format.GetString() switch
                    {
                        "float" => input.TryGetSingle(out var single) && float.IsFinite(single),
                        "double" => input.TryGetDouble(out var number) && double.IsFinite(number),
                        "decimal" => input.TryGetDecimal(out _),
                        _ => true
                    }));
            case "boolean":
                return input.ValueKind is JsonValueKind.True or JsonValueKind.False;
            case "null":
                return input.ValueKind == JsonValueKind.Null;
            default:
                return false;
        }
    }

    private static bool TryReadInteger(JsonElement input, out decimal integer)
    {
        integer = 0;
        if (input.ValueKind != JsonValueKind.Number)
            return false;
        if (input.TryGetInt64(out var signed))
        {
            integer = signed;
            return true;
        }
        if (input.TryGetUInt64(out var unsigned))
        {
            integer = unsigned;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Parses and takes ownership of a generated schema.
    /// </summary>
    public static JsonElement ParseSchema(string schema)
    {
        using var document = JsonDocument.Parse(schema);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Raises an invalid input error in a generated expression.
    /// </summary>
    public static T Missing<T>() => throw new WebMcpInputException();
}

[JsonSerializable(typeof(object))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(byte))]
[JsonSerializable(typeof(sbyte))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(ushort))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(uint))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(ulong))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(Guid))]
[JsonSerializable(typeof(DateTime))]
[JsonSerializable(typeof(DateTimeOffset))]
[JsonSerializable(typeof(DateOnly))]
[JsonSerializable(typeof(TimeOnly))]
[JsonSerializable(typeof(bool?))]
[JsonSerializable(typeof(byte?))]
[JsonSerializable(typeof(sbyte?))]
[JsonSerializable(typeof(short?))]
[JsonSerializable(typeof(ushort?))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(uint?))]
[JsonSerializable(typeof(long?))]
[JsonSerializable(typeof(ulong?))]
[JsonSerializable(typeof(float?))]
[JsonSerializable(typeof(double?))]
[JsonSerializable(typeof(decimal?))]
[JsonSerializable(typeof(Guid?))]
[JsonSerializable(typeof(DateTime?))]
[JsonSerializable(typeof(DateTimeOffset?))]
[JsonSerializable(typeof(DateOnly?))]
[JsonSerializable(typeof(TimeOnly?))]
internal sealed partial class BuiltInJsonContext : JsonSerializerContext;
