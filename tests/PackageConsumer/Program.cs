using System.Text.Json;
using Dottor.AspNetCore.Components.WebMCP;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using PackageConsumer;

await using var services = new ServiceCollection().AddWebMcp().AddLogging()
    .AddSingleton<IJSRuntime, PrerenderInterop>().BuildServiceProvider();
await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<Counter>());
var bindings = ((IWebMcpComponent)Counter.Instance!).GetWebMcpTools();
var increment = bindings.Single(binding => binding.Descriptor.Name == "increment");
var result = await increment.Handler(GeneratedToolJson.ParseSchema("{}"), default);
if (result.GetInt32() != 6)
    throw new InvalidOperationException("The generated binding did not apply the default argument.");

var echo = bindings.Single(binding => binding.Descriptor.Name == "echo");
var echoed = await echo.Handler(GeneratedToolJson.ParseSchema("""{"value":null}"""), default);
if (echoed.ValueKind != JsonValueKind.Null)
    throw new InvalidOperationException("The generated binding did not preserve explicit JSON null.");

try
{
    await echo.Handler(GeneratedToolJson.ParseSchema("{}"), default);
    throw new InvalidOperationException("The generated binding accepted a missing JsonElement argument.");
}
catch (WebMcpInputException) { }

var calculate = bindings.Single(binding => binding.Descriptor.Name == "calculate");
var product = await calculate.Handler(GeneratedToolJson.ParseSchema(
    """{"calculation":{"operation":1,"input":{"Values":[3,7]}}}"""), default);
if (product.GetInt32() != 21)
    throw new InvalidOperationException("The generated binding did not handle nested, renamed DTO properties and enum values.");

foreach (var invalid in new[]
{
    """{"calculation":{"operation":3,"input":{"Values":[3,7]}}}""",
    """{"calculation":{"operation":1.0,"input":{"Values":[3,7]}}}""",
    """{"calculation":{"operation":1,"input":{"Values":[3],"Values":[7]}}}""",
    """{"calculation":{"operation":1,"input":{"Values":[2147483648]}}}"""
})
{
    try
    {
        await calculate.Handler(GeneratedToolJson.ParseSchema(invalid), default);
        throw new InvalidOperationException("The generated binding accepted invalid nested JSON.");
    }
    catch (WebMcpInputException) { }
}

using var schema = JsonDocument.Parse(calculate.Descriptor.InputSchema);
var operands = schema.RootElement.GetProperty("properties").GetProperty("calculation")
    .GetProperty("properties").GetProperty("input").GetProperty("properties");
if (operands.TryGetProperty("InternalNote", out _))
    throw new InvalidOperationException("The generated schema exposed an unconditionally ignored property.");

Console.WriteLine("Installed package generated and invoked private tools on a derived Razor component.");

#pragma warning disable BL0016 // This test double performs no browser interop.
sealed class PrerenderInterop : IJSRuntime
{
    public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
        Complete<T>(identifier, args);

    private static ValueTask<T> Complete<T>(string identifier, object?[]? args) =>
        throw new InvalidOperationException("Prerendering attempted JavaScript interop.");

    public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        Complete<T>(identifier, args);
}
#pragma warning restore BL0016
