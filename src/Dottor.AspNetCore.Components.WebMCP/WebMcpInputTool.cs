using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Components;

namespace Dottor.AspNetCore.Components.WebMCP;

/// <summary>
/// Registers a typed Razor tool using a named scalar or an object JSON contract.
/// </summary>
/// <typeparam name="TInput">
/// The scalar or DTO input type.
/// </typeparam>
/// <typeparam name="TResult">
/// The serialized result type.
/// </typeparam>
public sealed class WebMcpInputTool<TInput, TResult> : WebMcpToolComponentBase
{
    private static readonly JsonSchemaExporterOptions ObjectSchemaOptions = new()
    {
        TreatNullObliviousAsNonNullable = true
    };

    private SchemaSettings? cachedSettings;
    private string? schema;
    private bool hasDefault;

    /// <summary>
    /// Gets or sets a synchronous handler.
    /// </summary>
    [Parameter] public Func<TInput, TResult>? Handler { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous Task handler.
    /// </summary>
    [Parameter] public Func<TInput, Task<TResult>>? TaskHandler { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous ValueTask handler.
    /// </summary>
    [Parameter] public Func<TInput, ValueTask<TResult>>? ValueTaskHandler { get; set; }

    /// <summary>
    /// Gets or sets the JSON property name for a single built-in scalar input. Omit for DTO inputs.
    /// </summary>
    [Parameter] public string? ParameterName { get; set; }

    /// <summary>
    /// Gets or sets the description of the named scalar parameter.
    /// </summary>
    [Parameter] public string? ParameterDescription { get; set; }

    /// <summary>
    /// Gets or sets the value used when the named scalar is omitted. Supplying this parameter makes it optional.
    /// </summary>
    [Parameter] public TInput DefaultValue { get; set; } = default!;

    /// <summary>
    /// Gets or sets the source-generated context for complex inputs and results.
    /// </summary>
    [Parameter] public JsonSerializerContext? JsonContext { get; set; }

    /// <summary>
    /// Gets or sets explicit source-generated input metadata.
    /// </summary>
    [Parameter] public JsonTypeInfo<TInput>? InputType { get; set; }

    /// <summary>
    /// Gets or sets explicit source-generated result metadata.
    /// </summary>
    [Parameter] public JsonTypeInfo<TResult>? ResultType { get; set; }

    /// <summary>
    /// Gets or sets an optional explicit schema override for a DTO input.
    /// </summary>
    [Parameter] public string? InputSchema { get; set; }

    /// <inheritdoc />
    public override Task SetParametersAsync(ParameterView parameters)
    {
        hasDefault = parameters.TryGetValue<TInput>(nameof(DefaultValue), out _);
        return base.SetParametersAsync(parameters);
    }

    /// <inheritdoc />
    protected override string? GetOutputSchema() =>
        GeneratedToolJson.ResultSchema(GeneratedToolJson.Resolve(ResultType, JsonContext));

    /// <inheritdoc />
    protected override string GetInputSchema()
    {
        ToolHandler.Validate(Handler, TaskHandler, ValueTaskHandler);
        var inputMetadata = ParameterName is null
            ? GeneratedToolJson.Resolve(InputType, JsonContext)
            : InputType ?? GeneratedToolJson.Scalar<TInput>();
        var settings = new SchemaSettings(inputMetadata, ParameterName,
            ParameterDescription, hasDefault, hasDefault ? DefaultValue : default!, InputSchema);
        if (cachedSettings != settings)
        {
            schema = BuildSchema(settings);
            cachedSettings = settings;
        }

        return schema!;
    }

    private static string BuildSchema(SchemaSettings settings)
    {
        var (metadata, name, description, optional, defaultValue, customSchema) = settings;
        if (name is null)
        {
            if (optional || description is not null)
                throw new InvalidOperationException("ParameterName is required for scalar parameter options.");
            if (customSchema is not null)
                return customSchema;
            if (metadata.Kind != JsonTypeInfoKind.Object)
                throw new InvalidOperationException("Supply ParameterName for a scalar or use a DTO with an object JSON contract.");

            return metadata.GetJsonSchemaAsNode(ObjectSchemaOptions).ToJsonString();
        }

        if (string.IsNullOrWhiteSpace(name) || customSchema is not null ||
            !ReferenceEquals(metadata, GeneratedToolJson.Scalar<TInput>()) ||
            typeof(TInput) == typeof(object) || typeof(TInput) == typeof(JsonElement))
            throw new InvalidOperationException("A named parameter requires a built-in scalar and an automatically generated schema.");

        var property = metadata.GetJsonSchemaAsNode().AsObject();
        if (description is not null)
            property["description"] = description;
        if (optional)
            property["default"] = JsonSerializer.SerializeToNode(defaultValue, metadata);

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { [name] = property },
            ["required"] = optional ? new JsonArray() : new JsonArray(JsonValue.Create(name)),
            ["additionalProperties"] = false
        }.ToJsonString();
    }

    /// <inheritdoc />
    protected override async ValueTask<JsonElement> ExecuteCoreAsync(JsonElement input)
    {
        var settings = cachedSettings!.Value;
        var argument = ReadInput(input, settings);
        var metadata = GeneratedToolJson.Resolve(ResultType, JsonContext);
        var result = await ((Handler, TaskHandler, ValueTaskHandler) switch
        {
            ({ } sync, _, _) => InvokeHandlerAsync(sync, () => ValueTask.FromResult(sync(argument))),
            (_, { } task, _) => InvokeHandlerAsync(task, () => new ValueTask<TResult>(task(argument))),
            (_, _, { } valueTask) => InvokeHandlerAsync(valueTask, () => valueTask(argument)),
            _ => throw new InvalidOperationException("A tool handler is required.")
        });
        return JsonSerializer.SerializeToElement(result, metadata);
    }

    private static TInput ReadInput(JsonElement input, SchemaSettings settings)
    {
        if (input.ValueKind != JsonValueKind.Object)
            throw new WebMcpInputException();

        if (settings.Name is not { } name)
            return GeneratedToolJson.Read(input, settings.Metadata, acceptsNull: false) ?? throw new WebMcpInputException();

        using var properties = input.EnumerateObject();
        if (!properties.MoveNext())
            return settings.Optional ? settings.DefaultValue : throw new WebMcpInputException();

        var argument = properties.Current;
        if (!argument.NameEquals(name) || properties.MoveNext())
            throw new WebMcpInputException();

        var value = GeneratedToolJson.Read(argument.Value, settings.Metadata, acceptsNull: default(TInput) is null);
        if (value is float single && !float.IsFinite(single) || value is double number && !double.IsFinite(number))
            throw new WebMcpInputException();
        return value;
    }

    private readonly record struct SchemaSettings(JsonTypeInfo<TInput> Metadata, string? Name, string? Description,
        bool Optional, TInput DefaultValue, string? CustomSchema);
}
