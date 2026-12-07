using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace Dottor.AspNetCore.Components.WebMCP;

/// <summary>
/// Registers a parameterless Razor tool that returns JSON null.
/// </summary>
public sealed class WebMcpAction : WebMcpToolComponentBase
{
    /// <summary>
    /// Gets or sets a parameterless void or Task handler.
    /// </summary>
    [Parameter] public EventCallback Handler { get; set; }

    /// <summary>
    /// Gets or sets a parameterless ValueTask handler.
    /// </summary>
    [Parameter] public Func<ValueTask>? ValueTaskHandler { get; set; }

    /// <inheritdoc />
    protected override string GetInputSchema()
    {
        if (Handler.HasDelegate == (ValueTaskHandler is not null))
            throw new InvalidOperationException("Set exactly one of Handler or ValueTaskHandler.");

        return base.GetInputSchema();
    }

    /// <inheritdoc />
    protected override async ValueTask<JsonElement> ExecuteCoreAsync(JsonElement input)
    {
        ValidateEmptyInput(input);
        if (ValueTaskHandler is { } handler)
        {
            return await InvokeHandlerAsync(handler, async () =>
            {
                await handler();
                return GeneratedToolJson.Null;
            });
        }

        await Handler.InvokeAsync();
        return GeneratedToolJson.Null;
    }
}
