using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Dottor.AspNetCore.Components.WebMCP;

/// <summary>
/// Registers and invokes tools in the current Blazor scope.
/// </summary>
public interface IWebMcpRegistry
{
    /// <summary>
    /// Checks whether the connected document exposes the WebMCP registration API.
    /// </summary>
    ValueTask<bool> IsSupportedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers a tool in the current scope.
    /// </summary>
    /// <returns>
    /// A lease whose disposal withdraws the tool from local and browser invocation
    /// and requests cancellation of in-flight calls through their cancellation tokens.
    /// </returns>
    ValueTask<IAsyncDisposable> RegisterToolAsync(
        WebMcpToolDescriptor descriptor, WebMcpHandler handler, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the tools available in this scope, including for local invocation.
    /// </summary>
    IReadOnlyList<WebMcpToolDescriptor> GetTools();

    /// <summary>
    /// Invokes a tool locally through the same handler used by the browser.
    /// </summary>
    ValueTask<JsonElement> InvokeAsync(string name, JsonElement input, CancellationToken cancellationToken = default);
}

/// <summary>
/// Provides strongly typed registration with explicit JSON metadata.
/// </summary>
public static class WebMcpRegistryExtensions
{
    /// <summary>
    /// Registers a typed handler using caller-provided JSON metadata.
    /// </summary>
    /// <returns>
    /// A lease whose disposal withdraws the tool and requests cancellation of in-flight calls.
    /// </returns>
    public static ValueTask<IAsyncDisposable> RegisterToolAsync<TInput, TResult>(
        this IWebMcpRegistry registry, WebMcpToolDescriptor descriptor,
        Func<TInput, CancellationToken, ValueTask<TResult>> handler,
        JsonTypeInfo<TInput> inputType, JsonTypeInfo<TResult> resultType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (descriptor.OutputSchema is null)
            descriptor = descriptor with { OutputSchema = GeneratedToolJson.ResultSchema(resultType) };

        return registry.RegisterToolAsync(descriptor, Bind(handler, inputType, resultType), cancellationToken);
    }

    internal static WebMcpHandler Bind<TInput, TResult>(
        Func<TInput, CancellationToken, ValueTask<TResult>> handler,
        JsonTypeInfo<TInput> inputType, JsonTypeInfo<TResult> resultType) =>
        async (input, token) =>
        {
            var value = input.Deserialize(inputType) ?? throw new WebMcpInputException();
            return JsonSerializer.SerializeToElement(await handler(value, token), resultType);
        };
}

/// <summary>
/// Indicates that a tool failed with a sanitized, agent-facing message.
/// </summary>
public sealed class WebMcpExecutionException : Exception
{
    internal WebMcpExecutionException(string message) : base(message) { }
}
