using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Components;

namespace Dottor.AspNetCore.Components.WebMCP;

/// <summary>
/// Registers a parameterless Razor tool with a typed result.
/// </summary>
/// <typeparam name="TResult">
/// The serialized result type.
/// </typeparam>
public sealed class WebMcpFunction<TResult> : WebMcpToolComponentBase
{
    /// <summary>
    /// Gets or sets a synchronous handler.
    /// </summary>
    [Parameter] public Func<TResult>? Handler { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous Task handler.
    /// </summary>
    [Parameter] public Func<Task<TResult>>? TaskHandler { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous ValueTask handler.
    /// </summary>
    [Parameter] public Func<ValueTask<TResult>>? ValueTaskHandler { get; set; }

    /// <summary>
    /// Gets or sets the source-generated JSON context for a complex result.
    /// </summary>
    [Parameter] public JsonSerializerContext? JsonContext { get; set; }

    /// <summary>
    /// Gets or sets explicit source-generated result metadata.
    /// </summary>
    [Parameter] public JsonTypeInfo<TResult>? ResultType { get; set; }

    /// <inheritdoc />
    protected override string? GetOutputSchema() =>
        GeneratedToolJson.ResultSchema(GeneratedToolJson.Resolve(ResultType, JsonContext));

    /// <inheritdoc />
    protected override string GetInputSchema()
    {
        ToolHandler.Validate(Handler, TaskHandler, ValueTaskHandler);
        return base.GetInputSchema();
    }

    /// <inheritdoc />
    protected override async ValueTask<JsonElement> ExecuteCoreAsync(JsonElement input)
    {
        ValidateEmptyInput(input);
        var metadata = GeneratedToolJson.Resolve(ResultType, JsonContext);
        var result = await ((Handler, TaskHandler, ValueTaskHandler) switch
        {
            ({ } sync, _, _) => InvokeHandlerAsync(sync, () => ValueTask.FromResult(sync())),
            (_, { } task, _) => InvokeHandlerAsync(task, () => new ValueTask<TResult>(task())),
            (_, _, { } valueTask) => InvokeHandlerAsync(valueTask, valueTask),
            _ => throw new InvalidOperationException("A tool handler is required.")
        });
        return JsonSerializer.SerializeToElement(result, metadata);
    }
}

internal static class ToolHandler
{
    internal static void Validate(Delegate? handler, Delegate? taskHandler, Delegate? valueTaskHandler)
    {
        var count = (handler is null ? 0 : 1) + (taskHandler is null ? 0 : 1) + (valueTaskHandler is null ? 0 : 1);
        if (count != 1)
            throw new InvalidOperationException("Set exactly one of Handler, TaskHandler or ValueTaskHandler.");
    }
}
