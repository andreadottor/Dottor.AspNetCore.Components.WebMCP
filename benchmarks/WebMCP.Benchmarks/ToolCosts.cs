using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using BenchmarkDotNet.Attributes;
using Dottor.AspNetCore.Components.WebMCP;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace WebMcp.Benchmarks;

[MemoryDiagnoser]
public class ToolCosts
{
    private static readonly MethodInfo Method = typeof(ToolCosts).GetMethod(nameof(Add))!;
    private static readonly object[] Arguments = [7, 5];
    private static readonly JsonElement Simple = GeneratedToolJson.ParseSchema("""{"left":7,"right":5}""");
    private static readonly JsonElement Complex = GeneratedToolJson.ParseSchema("""{"Values":[7,5],"Label":"demo"}""");
    private readonly IWebMcpComponent owner = new BenchmarkToolOwner();
    private WebMcpToolDescriptor descriptor = null!;

    [GlobalSetup]
    public void Setup() => descriptor = owner.GetWebMcpTools()[0].Descriptor;

    [Benchmark]
    public string[] ReflectionDiscovery() => typeof(BenchmarkToolOwner).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(method => method.IsDefined(typeof(WebMcpToolAttribute))).Select(method => method.Name).ToArray();

    [Benchmark]
    public IReadOnlyList<WebMcpToolBinding> GeneratedDiscovery() => owner.GetWebMcpTools();

    [Benchmark]
    public WebMcpToolDescriptor NewDescriptor() => new(descriptor.Name, descriptor.Description, descriptor.InputSchema);

    [Benchmark]
    public string ReflectionSchema()
    {
        var parameters = Method.GetParameters();
        return JsonSerializer.Serialize(new
        {
            type = "object",
            properties = parameters.ToDictionary(parameter => parameter.Name!,
                parameter => new { type = parameter.ParameterType == typeof(int) ? "integer" : "string" }),
            required = parameters.Select(parameter => parameter.Name).ToArray()
        });
    }

    [Benchmark]
    public string GeneratedSchema() => descriptor.InputSchema;

    [Benchmark]
    public int BindSimple() => GeneratedToolJson.Read(Simple.GetProperty("left"), GeneratedToolJson.Scalar<int>(), false) +
        GeneratedToolJson.Read(Simple.GetProperty("right"), GeneratedToolJson.Scalar<int>(), false);

    [Benchmark]
    public Payload? BindComplex() => Complex.Deserialize(BenchmarkJson.Default.Payload);

    [Benchmark(Baseline = true)]
    public object? ReflectionInvoke() => Method.Invoke(null, Arguments);

    [Benchmark]
    public int TypedInvoke() => Add((int)Arguments[0], (int)Arguments[1]);

    [Benchmark]
    public JsonElement SerializeComplex() => JsonSerializer.SerializeToElement(new Payload([7, 5], "demo"), BenchmarkJson.Default.Payload);

    public static int Add(int left, int right) => left + right;
}

internal sealed partial class BenchmarkToolOwner : ComponentBase, IWebMcpComponent
{
    [WebMcpToolAttribute]
    [Description("Adds two integers.")]
    public int Add(int left, int right) => ToolCosts.Add(left, right);
}

[MemoryDiagnoser]
public class RegistrationCosts
{
    private ServiceProvider services = null!;
    private WebMcpToolDescriptor[] descriptors = null!;

    [Params(1, 10, 100)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        services = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime, OfflineBrowser>().AddWebMcp().BuildServiceProvider();
        descriptors = Enumerable.Range(0, Count)
            .Select(index => new WebMcpToolDescriptor($"tool_{index}", "Measures scope registration.", """{"type":"object"}"""))
            .ToArray();
    }

    [GlobalCleanup]
    public async Task Cleanup() => await services.DisposeAsync();

    [Benchmark]
    public async Task RegisterAndDispose()
    {
        await using var scope = services.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IWebMcpRegistry>();
        foreach (var descriptor in descriptors)
            await registry.RegisterToolAsync(descriptor, static (_, _) => ValueTask.FromResult(GeneratedToolJson.Null));
    }

#pragma warning disable BL0016 // This test double performs no browser interop.
    private sealed class OfflineBrowser : IJSRuntime, IJSObjectReference
    {
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
            Complete<T>(identifier, args);

        private ValueTask<T> Complete<T>(string identifier, object?[]? args) =>
            ValueTask.FromResult(identifier == "import" ? (T)(object)this : default!);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            Complete<T>(identifier, args);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

#pragma warning restore BL0016
}

public sealed record Payload(int[] Values, string Label);

[JsonSerializable(typeof(Payload))]
internal sealed partial class BenchmarkJson : JsonSerializerContext;
