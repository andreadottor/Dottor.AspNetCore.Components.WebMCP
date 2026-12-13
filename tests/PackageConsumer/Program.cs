using System.Text.Json;
using Dottor.AspNetCore.Components.WebMCP;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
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

foreach (var name in new[] { "unknown_operation", "unknown_calculation" })
{
    var binding = bindings.Single(tool => tool.Descriptor.Name == name);
    var value = await binding.Handler(GeneratedToolJson.ParseSchema("{}"), default);
    using var output = JsonDocument.Parse(binding.Descriptor.OutputSchema!);
    var shape = output.RootElement;
    if (name == "unknown_calculation")
    {
        value = value.GetProperty("operation");
        shape = shape.GetProperty("properties").GetProperty("operation");
    }
    Check(value.GetInt32() == 42 && !shape.TryGetProperty("enum", out _) &&
        shape.GetProperty("type").GetString() == "integer" &&
        shape.GetProperty("minimum").GetInt32() == byte.MinValue &&
        shape.GetProperty("maximum").GetInt32() == byte.MaxValue,
        $"The output schema for {name} must allow unnamed values of the underlying type.");
}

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

await VerifyRazorToolHandlersAndRenderingAsync();

Console.WriteLine("Installed package compiled and executed generated, simplified and advanced Razor tools.");

static async Task VerifyRazorToolHandlersAndRenderingAsync()
{
    var browser = new LocalBrowser();
    await using var container = new ServiceCollection().AddWebMcp().AddLogging()
        .AddSingleton<IJSRuntime>(browser).BuildServiceProvider();
    await using var interactive = new InteractiveRenderer(container);
    var root = await interactive.Dispatcher.InvokeAsync(interactive.MountAsync);
    var registry = container.GetRequiredService<IWebMcpRegistry>();

    async Task<JsonElement> RunAsync(string name, string input = "{}") =>
        await registry.InvokeAsync(name, GeneratedToolJson.ParseSchema(input));

    async Task ExpectDisplayAsync(int expected) =>
        Check((await interactive.Dispatcher.InvokeAsync(() => interactive.ReadDisplay(root))) == expected.ToString(),
            $"The owner did not render the displayed value {expected}.");

    Check((await RunAsync("reset")).ValueKind == JsonValueKind.Null, "The void handler did not return JSON null.");
    await ExpectDisplayAsync(0);
    Check((await RunAsync("async_reset")).ValueKind == JsonValueKind.Null, "The Task handler did not return JSON null.");
    await ExpectDisplayAsync(10);
    Check((await RunAsync("value_task_reset")).ValueKind == JsonValueKind.Null, "The ValueTask handler did not return JSON null.");
    await ExpectDisplayAsync(20);
    Check((await RunAsync("current")).GetInt32() == 20, "The synchronous handler did not serialize its scalar result.");
    Check((await RunAsync("task_result")).GetInt32() == 21, "The Task handler did not serialize its result.");
    await ExpectDisplayAsync(21);
    Check((await RunAsync("value_task_result")).GetInt32() == 22, "The ValueTask handler did not serialize its result.");
    await ExpectDisplayAsync(22);

    foreach (var name in new[] { "canceled_task", "canceled_value_task" })
    {
        try
        {
            var unexpected = await RunAsync(name);
            throw new InvalidOperationException($"Canceled handler {name} returned a successful result: {unexpected.GetRawText()}.");
        }
        catch (WebMcpExecutionException exception) when (exception.Message == "Tool execution failed.") { }
    }

    using var scalar = JsonDocument.Parse(registry.GetTools().Single(tool => tool.Name == "add").InputSchema);
    var amount = scalar.RootElement.GetProperty("properties").GetProperty("amount");
    Check(amount.GetProperty("type").GetString() == "integer" && amount.GetProperty("default").GetInt32() == 2 &&
        amount.GetProperty("description").GetString() == "Amount to add.", "The scalar schema differs from its declaration.");
    Check((await RunAsync("add")).GetInt32() == 24, "The scalar handler did not apply the default.");
    Check((await RunAsync("add", """{"amount":3}""")).GetInt32() == 27, "The scalar handler did not bind the named input.");
    await ExpectDisplayAsync(27);
    Check((await RunAsync("nullable")).ValueKind == JsonValueKind.Null &&
        (await RunAsync("nullable", """{"value":12}""")).GetInt32() == 12, "Nullable scalar binding lost its default or result.");

    foreach (var (name, input) in new (string, string)[]
    {
        ("reset", """{"unexpected":1}"""),
        ("add", """{"amount":1,"amount":2}"""),
        ("add", """{"amount":null}"""),
        ("add", """{"amount":2147483648}""")
    })
    {
        try
        {
            await RunAsync(name, input);
            throw new InvalidOperationException($"Tool {name} accepted invalid arguments.");
        }
        catch (WebMcpExecutionException exception) when (exception.Message == "Invalid tool arguments.") { }
    }

    const string dtoInput = """{"operation":1,"input":{"Values":[3,7]}}""";
    using var dto = JsonDocument.Parse(registry.GetTools().Single(tool => tool.Name == "dto").InputSchema);
    using var output = JsonDocument.Parse(registry.GetTools().Single(tool => tool.Name == "dto").OutputSchema!);
    Check(output.RootElement.GetProperty("properties").TryGetProperty("operation", out _),
        "The generated result schema lost the serialized property name.");
    var advanced = registry.GetTools().Single(tool => tool.Name == "advanced");
    Check(advanced.Title == "Advanced" && advanced.UntrustedContentHint && advanced.Debugging &&
        advanced.OutputSchema!.Contains("Custom result", StringComparison.Ordinal), "Explicit tool metadata was lost.");
    var dtoProperties = dto.RootElement.GetProperty("properties");
    Check(dtoProperties.TryGetProperty("operation", out _) && dtoProperties.TryGetProperty("input", out _) &&
        !dtoProperties.TryGetProperty("Operation", out _), "DTO schema ignored source-generated JSON property names.");
    Check((await RunAsync("dto", dtoInput)).GetProperty("input").GetProperty("Values")[1].GetInt32() == 7,
        "The DTO handler did not bind and serialize its input.");
    Check((await RunAsync("advanced", dtoInput)).GetProperty("operation").GetInt32() == 1,
        "The advanced registration lost its explicit metadata or handler.");
    await ExpectDisplayAsync(30);
    Check(registry.GetTools().Single(tool => tool.Name == "advanced").InputSchema.Contains("Custom inputs", StringComparison.Ordinal),
        "The advanced registration lost its custom schema.");

    Check(browser.RegistrationCount == registry.GetTools().Count, "Rendering an updated owner repeated a browser registration.");
    await interactive.Dispatcher.InvokeAsync(() => interactive.Unmount(root));
    Check(registry.GetTools().Count == 0, "Unmounting the Razor component left tools registered.");
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

#pragma warning disable BL0006 // Observe actual Razor render batches without a browser in the package smoke test.
sealed class InteractiveRenderer(IServiceProvider services) : Renderer(services, services.GetRequiredService<ILoggerFactory>())
{
    public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

    public async Task<int> MountAsync()
    {
        var id = AssignRootComponentId(InstantiateComponent(typeof(Counter)));
        await RenderRootComponentAsync(id);
        return id;
    }

    public string ReadDisplay(int id)
    {
        var frames = GetCurrentRenderTreeFrames(id);
        for (var index = 0; index < frames.Count - 1; index++)
            if (frames.Array[index] is { FrameType: RenderTreeFrameType.Element, ElementName: "output" })
                return frames.Array[index + 1].TextContent;
        throw new InvalidOperationException("The counter output was not rendered.");
    }

    public void Unmount(int id) => RemoveRootComponent(id);

    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;
    protected override void HandleException(Exception exception) => throw new InvalidOperationException("Razor rendering failed.", exception);
}
#pragma warning restore BL0006

#pragma warning disable BL0016 // This test double performs no browser interop.
sealed class LocalBrowser : IJSRuntime, IJSObjectReference
{
    public int RegistrationCount { get; private set; }

    public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
        InvokeAsync<T>(identifier, default, args);

    public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args)
    {
        if (identifier == "register")
            RegistrationCount++;
        return ValueTask.FromResult(identifier switch
        {
            "import" => (T)(object)this,
            "isSupported" => (T)(object)true,
            _ => default!
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
#pragma warning restore BL0016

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
