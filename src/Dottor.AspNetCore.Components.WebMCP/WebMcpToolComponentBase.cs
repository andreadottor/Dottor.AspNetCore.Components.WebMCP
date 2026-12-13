using System.ComponentModel;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Dottor.AspNetCore.Components.WebMCP;

/// <summary>
/// Provides the common registration lifecycle for the simplified Razor tool components.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class WebMcpToolComponentBase : ComponentBase, IAsyncDisposable
{
    internal const string EmptySchema = """{"type":"object","properties":{},"required":[],"additionalProperties":false}""";

    private ToolOwnership? ownership;
    private WebMcpToolBinding[] bindings = [];

    [Inject] private IWebMcpRegistry Registry { get; set; } = default!;
    [Inject] private ILogger<WebMcpToolComponentBase> Logger { get; set; } = default!;

    /// <summary>
    /// Gets or sets the unique tool name.
    /// </summary>
    [Parameter, EditorRequired] public string Name { get; set; } = "";

    /// <summary>
    /// Gets or sets the tool description.
    /// </summary>
    [Parameter, EditorRequired] public string Description { get; set; } = "";

    /// <summary>
    /// Gets or sets whether to advertise the tool.
    /// </summary>
    [Parameter] public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets an explicit completion callback for the owning component.
    /// </summary>
    [Parameter] public EventCallback Completed { get; set; }

    /// <summary>
    /// Gets or sets whether the tool only reads application state.
    /// </summary>
    [Parameter] public bool ReadOnlyHint { get; set; }

    /// <summary>
    /// Gets or sets whether the tool performs significant or irreversible actions.
    /// </summary>
    [Parameter] public bool ConsequentialHint { get; set; }

    /// <summary>Gets or sets the optional display label.</summary>
    [Parameter] public string? Title { get; set; }
    /// <summary>Gets or sets the optional JSON Schema object describing the result.</summary>
    [Parameter] public string? OutputSchema { get; set; }
    /// <summary>Gets or sets whether the result can contain untrusted content.</summary>
    [Parameter] public bool UntrustedContentHint { get; set; }
    /// <summary>Gets or sets whether the tool is intended for developer tooling.</summary>
    [Parameter] public bool Debugging { get; set; }

    /// <summary>Gets the schema inferred from the result metadata, if available.</summary>
    protected virtual string? GetOutputSchema() => null;

    /// <inheritdoc />
    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (Enabled)
        {
            var schema = GetInputSchema();
            var output = OutputSchema ?? GetOutputSchema();
            var descriptor = bindings.Length == 0 ? null : bindings[0].Descriptor;
            if (descriptor is null || descriptor.Name != Name || descriptor.Description != Description ||
                descriptor.InputSchema != schema || descriptor.ReadOnlyHint != ReadOnlyHint ||
                descriptor.ConsequentialHint != ConsequentialHint || descriptor.Title != Title ||
                descriptor.OutputSchema != output || descriptor.UntrustedContentHint != UntrustedContentHint ||
                descriptor.Debugging != Debugging)
            {
                bindings = [new(new(Name, Description, schema, ReadOnlyHint, ConsequentialHint)
                {
                    Title = Title, OutputSchema = output, UntrustedContentHint = UntrustedContentHint, Debugging = Debugging
                }, ExecuteAsync)];
            }
        }

        return (ownership ??= new ToolOwnership(Registry, Logger)).UpdateAsync(Enabled ? bindings : []);
    }

    /// <summary>
    /// Gets the JSON Schema describing the tool input.
    /// </summary>
    protected virtual string GetInputSchema() => EmptySchema;

    /// <summary>
    /// Executes the tool on the renderer dispatcher.
    /// </summary>
    protected abstract ValueTask<JsonElement> ExecuteCoreAsync(JsonElement input);

    /// <summary>
    /// Validates an empty input object.
    /// </summary>
    protected static void ValidateEmptyInput(JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object || input.EnumerateObject().MoveNext())
            throw new WebMcpInputException();
    }

    /// <summary>
    /// Runs a typed handler, using the delegate's Blazor event receiver when available.
    /// </summary>
    protected async ValueTask<T> InvokeHandlerAsync<T>(Delegate handler, Func<ValueTask<T>> invoke)
    {
        if (Completed.HasDelegate || handler.Target is not IHandleEvent receiver)
            return await invoke();

        Task? execution = null;
        T result = default!;
        await receiver.HandleEventAsync(new EventCallbackWorkItem((Func<Task>)(() => execution = ExecuteAsync())), null);
        // Blazor can suppress cancellation of the event callback. Observe the handler's task directly.
        await (execution ?? throw new InvalidOperationException("The event receiver did not execute the tool handler."));
        return result;

        async Task ExecuteAsync() => result = await invoke();
    }

    private async ValueTask<JsonElement> ExecuteAsync(JsonElement input, CancellationToken token)
    {
        JsonElement result = default;
        await InvokeAsync(async () =>
        {
            token.ThrowIfCancellationRequested();
            try
            {
                result = await ExecuteCoreAsync(input);
            }
            finally
            {
                if (Completed.HasDelegate && !token.IsCancellationRequested)
                    await Completed.InvokeAsync();
            }
        });
        return result;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ownership?.DisposeAsync() ?? ValueTask.CompletedTask;
}
