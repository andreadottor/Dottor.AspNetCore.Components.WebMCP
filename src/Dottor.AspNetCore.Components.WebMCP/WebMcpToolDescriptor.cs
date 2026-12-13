using System.Text.Json;

namespace Dottor.AspNetCore.Components.WebMCP;

/// <summary>
/// Describes a tool owned by the current browser document.
/// </summary>
/// <param name="Name">
/// The unique tool name.
/// </param>
/// <param name="Description">
/// A description of what the agent can do with the tool.
/// </param>
/// <param name="InputSchema">
/// A JSON Schema object serialized as a string.
/// </param>
/// <param name="ReadOnlyHint">
/// Whether the tool only reads application state.
/// </param>
/// <param name="ConsequentialHint">
/// Whether the tool performs significant, real-world or irreversible actions.
/// </param>
public sealed record WebMcpToolDescriptor(
    string Name, string Description, string InputSchema,
    bool ReadOnlyHint = false, bool ConsequentialHint = false)
{
    /// <summary>Gets the optional display label.</summary>
    public string? Title { get; init; }
    /// <summary>Gets the optional JSON Schema object describing the result.</summary>
    public string? OutputSchema { get; init; }
    /// <summary>Gets whether the result can contain untrusted content.</summary>
    public bool UntrustedContentHint { get; init; }
    /// <summary>Gets whether the tool is intended for developer tooling.</summary>
    public bool Debugging { get; init; }
}

/// <summary>
/// Marks an instance method as a source-generated tool.
/// </summary>
/// <param name="name">
/// The optional explicit tool name.
/// </param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class WebMcpToolAttribute(string? name = null) : Attribute
{
    /// <summary>
    /// Gets the explicit name, when specified.
    /// </summary>
    public string? Name { get; } = name;
    /// <summary>
    /// Gets or sets the read-only hint.
    /// </summary>
    public bool ReadOnlyHint { get; set; }
    /// <summary>
    /// Gets or sets the consequential action hint.
    /// </summary>
    public bool ConsequentialHint { get; set; }
    /// <summary>Gets or sets the optional display label.</summary>
    public string? Title { get; set; }
    /// <summary>Gets or sets the optional JSON Schema object describing the result.</summary>
    public string? OutputSchema { get; set; }
    /// <summary>Gets or sets whether the result can contain untrusted content.</summary>
    public bool UntrustedContentHint { get; set; }
    /// <summary>Gets or sets whether the tool is intended for developer tooling.</summary>
    public bool Debugging { get; set; }
    /// <summary>Gets or sets the name of an instance bool property or parameterless bool method
    /// that controls whether the tool is advertised after each interactive render.</summary>
    public string? EnabledWhen { get; set; }
}

/// <summary>
/// Identifies a user-authored JSON source-generation context for tool parameters and results.
/// </summary>
/// <param name="contextType">
/// The type of the JSON context.
/// </param>
[AttributeUsage(AttributeTargets.Class)]
public sealed class WebMcpJsonContextAttribute(Type contextType) : Attribute
{
    /// <summary>
    /// Gets the JSON context type.
    /// </summary>
    public Type ContextType { get; } = contextType;
}

/// <summary>
/// Represents invalid arguments at the tool binding boundary.
/// </summary>
public sealed class WebMcpInputException : Exception;

/// <summary>
/// Executes a tool using JSON input and returns a JSON result.
/// </summary>
public delegate ValueTask<JsonElement> WebMcpHandler(JsonElement input, CancellationToken cancellationToken);

/// <summary>
/// Associates a descriptor with a handler for a component instance.
/// </summary>
/// <param name="Descriptor">
/// The browser-facing tool description.
/// </param>
/// <param name="Handler">
/// The function that executes the tool.
/// </param>
public sealed record WebMcpToolBinding(WebMcpToolDescriptor Descriptor, WebMcpHandler Handler)
{
    /// <summary>
    /// Gets the optional availability predicate evaluated after the owning component renders.
    /// </summary>
    public Func<bool>? IsAvailable { get; init; }
}

/// <summary>
/// Exposes instance tool bindings to the interactive lifecycle component.
/// </summary>
public interface IWebMcpComponent
{
    /// <summary>
    /// Gets bindings for the current component instance.
    /// </summary>
    IReadOnlyList<WebMcpToolBinding> GetWebMcpTools();
}
