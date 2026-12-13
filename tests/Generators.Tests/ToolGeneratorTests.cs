using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Dottor.AspNetCore.Components.WebMCP;
using Dottor.AspNetCore.Components.WebMCP.Generators;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace WebMcp.Tests;

public sealed class ToolGeneratorTests
{
    private const string Source = """
        #nullable enable
        using System.ComponentModel;
        using System.Threading;
        using System.Threading.Tasks;
        using Dottor.AspNetCore.Components.WebMCP;
        using Microsoft.AspNetCore.Components;

        namespace Test.Tools;
        public partial class Example : ComponentBase
        {
            public static Example? Instance;
            protected override void OnInitialized() => Instance = this;

            [WebMcpToolAttribute]
            [Description("Adds to an optional value")]
            private async ValueTask<int> AddAsync(int required, int amount = 3, int? extra = null,
                CancellationToken cancellationToken = default)
            {
                await Task.Yield();
                cancellationToken.ThrowIfCancellationRequested();
                return required + amount + (extra ?? 0);
            }

            [WebMcpToolAttribute("current_text", ReadOnlyHint = true, Title = "Current text",
                UntrustedContentHint = true, Debugging = true)]
            [Description("Echoes optional text")]
            public string? GetText(string? text) => text;

            [WebMcpTool]
            [Description("Checks a finite floating point value")]
            private bool IsPositive(float value) => value > 0;
        }
        """;

    [Fact]
    public async Task GeneratedPartialCompilesAndExecutesPrivateAsyncAndPublicNullableBindings()
    {
        var driver = CreateDriver();
        var compilation = Compilation(Source);
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var diagnostics);
        Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
        using var buffer = new MemoryStream();
        var emit = updated.Emit(buffer);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        buffer.Position = 0;
        var loadContext = new AssemblyLoadContext("GeneratedTools", isCollectible: true);

        try
        {
            var type = loadContext.LoadFromStream(buffer).GetType("Test.Tools.Example", throwOnError: true)!;
            using var services = new ServiceCollection().BuildServiceProvider();
            await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
            await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync(type));
            var component = (IWebMcpComponent)type.GetField("Instance", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
            var bindings = component.GetWebMcpTools();
            var add = Assert.Single(bindings, binding => binding.Descriptor.Name == "add_async");
            using var output = JsonDocument.Parse(add.Descriptor.OutputSchema!);
            Assert.Equal("integer", output.RootElement.GetProperty("type").GetString());
            var echo = Assert.Single(bindings, binding => binding.Descriptor.Name == "current_text").Descriptor;
            Assert.Equal("Current text", echo.Title);
            Assert.True(echo.UntrustedContentHint);
            Assert.True(echo.Debugging);
            using var nullable = JsonDocument.Parse(echo.OutputSchema!);
            Assert.Equal("null", nullable.RootElement.GetProperty("anyOf")[1].GetProperty("type").GetString());
            using var schema = JsonDocument.Parse(add.Descriptor.InputSchema);
            Assert.Equal(3, schema.RootElement.GetProperty("properties").GetProperty("amount").GetProperty("default").GetInt32());
            Assert.Equal("required", Assert.Single(schema.RootElement.GetProperty("required").EnumerateArray()).GetString());
            var required = schema.RootElement.GetProperty("properties").GetProperty("required");
            Assert.Equal(int.MinValue, required.GetProperty("minimum").GetInt32());
            Assert.Equal(int.MaxValue, required.GetProperty("maximum").GetInt32());
            var value = await add.Handler(GeneratedToolJson.ParseSchema("""{"required":10,"extra":2}"""), default);
            Assert.Equal(15, value.GetInt32());
            await Assert.ThrowsAsync<WebMcpInputException>(() => add.Handler(GeneratedToolJson.ParseSchema("{}"), default).AsTask());
            await Assert.ThrowsAsync<WebMcpInputException>(() => add.Handler(GeneratedToolJson.ParseSchema("""{"required":"10"}"""), default).AsTask());
            foreach (var invalid in new[] { """{"required":1,"required":2}""", """{"required":null}""",
                """{"required":2147483648}""", """{"required":1.0}""", """{"required":1e0}""" })
                await Assert.ThrowsAsync<WebMcpInputException>(() =>
                    add.Handler(GeneratedToolJson.ParseSchema(invalid), default).AsTask());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                add.Handler(GeneratedToolJson.ParseSchema("""{"required":10}"""), new CancellationToken(true)).AsTask());

            var text = Assert.Single(bindings, binding => binding.Descriptor.Name == "current_text");
            Assert.True(text.Descriptor.ReadOnlyHint);
            Assert.Equal(JsonValueKind.Null, (await text.Handler(GeneratedToolJson.ParseSchema("""{"text":null}"""), default)).ValueKind);
            Assert.Equal("hello", (await text.Handler(GeneratedToolJson.ParseSchema("""{"text":"hello"}"""), default)).GetString());

            var finite = Assert.Single(bindings, binding => binding.Descriptor.Name == "is_positive");
            Assert.True((await finite.Handler(GeneratedToolJson.ParseSchema("""{"value":3.4e38}"""), default)).GetBoolean());
            await Assert.ThrowsAsync<WebMcpInputException>(() =>
                finite.Handler(GeneratedToolJson.ParseSchema("""{"value":3.5e38}"""), default).AsTask());
        }
        finally
        {
            loadContext.Unload();
        }
    }

    [Fact]
    public void ExplicitOutputSchemaReplacesTheInferredResult()
    {
        var source = Source.Replace("[WebMcpToolAttribute]", """[WebMcpToolAttribute(OutputSchema = "{}")]""",
            StringComparison.Ordinal);
        var result = CreateDriver().RunGenerators(Compilation(source)).GetRunResult();
        Assert.Empty(result.Diagnostics);
        Assert.Contains("OutputSchema = \"{}\"", Assert.Single(result.GeneratedTrees).ToString());
    }

    [Fact]
    public void RepeatedRunCachesAttributedSyntaxAndProducesIdenticalSources()
    {
        var compilation = Compilation(Source);
        var first = CreateDriver().RunGenerators(compilation);
        var rerun = first.RunGenerators(compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("internal class Unrelated;")));
        Assert.Equal(
            first.GetRunResult().GeneratedTrees.Select(tree => tree.GetText().ToString()),
            rerun.GetRunResult().GeneratedTrees.Select(tree => tree.GetText().ToString()));
        Assert.All(rerun.GetRunResult().Results.Single().TrackedSteps["WebMcpAttributedMethods"]
            .SelectMany(step => step.Outputs), output => Assert.True(output.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, output.Reason.ToString()));
    }

    [Theory]
    [InlineData("public int Value { get; }")]
    [InlineData("public int Value { get; private set; }")]
    public void ReportsInputPropertiesThatTheSerializerCannotPopulate(string property)
    {
        var source = Source.Replace("int required", "Request required", StringComparison.Ordinal) +
            $"\npublic sealed class Request {{ {property} }}";
        var result = CreateDriver().RunGenerators(Compilation(source)).GetRunResult();
        var diagnostic = Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "WMCP002");
        Assert.Contains("'required'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReportsBothDuplicateDeclarationsAndMissingMetadata()
    {
        var source = Source.Replace("current_text", "add_async", StringComparison.Ordinal);
        var result = CreateDriver().RunGenerators(Compilation(source)).GetRunResult();
        Assert.Equal(2, result.Diagnostics.Count(diagnostic => diagnostic.Id == "WMCP001" && diagnostic.Location.IsInSource));
        var metadata = CreateDriver().RunGenerators(Compilation(Source.Replace("string? text) => text", "System.Guid[] text) => null", StringComparison.Ordinal)))
            .GetRunResult();
        Assert.Contains(metadata.Diagnostics, diagnostic => diagnostic.Id == "WMCP008" && diagnostic.Location.IsInSource);
    }

    [Theory]
    [InlineData("public partial class Example", "public class Example", "WMCP010")]
    [InlineData("Example : ComponentBase", "Example", "WMCP006")]
    [InlineData("AddAsync(int required", "AddAsync<T>(int required", "WMCP005")]
    [InlineData("AddAsync(int required", "AddAsync(ref int required", "WMCP007")]
    [InlineData("current_text", "invalid name", "WMCP009")]
    [InlineData("int required", "global::System.Uri required", "WMCP002")]
    [InlineData("public string? GetText(string? text) => text;", "public object GetText(string? text) => new object();", "WMCP003")]
    [InlineData("""[Description("Echoes optional text")]""", "", "WMCP004")]
    public void ReportsUnsupportedSignaturesAtTheirSourceLocation(
        string original, string replacement, string diagnosticId)
    {
        var result = CreateDriver().RunGenerators(Compilation(
            Source.Replace(original, replacement, StringComparison.Ordinal))).GetRunResult();

        var matches = result.Diagnostics.Where(diagnostic => diagnostic.Id == diagnosticId).ToArray();
        Assert.Equal(diagnosticId is "WMCP006" or "WMCP010" ? 3 : 1, matches.Length);
        Assert.All(matches, diagnostic =>
        {
            Assert.True(diagnostic.Location.IsInSource);
            Assert.Equal(diagnosticId == "WMCP004" ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, diagnostic.Severity);
        });
    }

    [Theory]
    [InlineData("private bool CanRun => true;", "this.@CanRun")]
    [InlineData("private bool CanRun() => true;", "this.@CanRun()")]
    public void AvailabilityUsesAStaticallyBoundMember(string member, string expectedAccess)
    {
        var source = Source.Replace("[WebMcpToolAttribute]", "[WebMcpTool(EnabledWhen = nameof(CanRun))]", StringComparison.Ordinal)
            .Replace("public static Example? Instance;", member + " public static Example? Instance;", StringComparison.Ordinal);
        CreateDriver().RunGeneratorsAndUpdateCompilation(Compilation(source), out var updated, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Empty(updated.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        var generated = Assert.Single(updated.SyntaxTrees.Skip(1)).ToString();
        Assert.Contains("IsAvailable = () => " + expectedAccess + " }", generated);
    }

    [Theory]
    [InlineData("")]
    [InlineData("private bool CanRun;")]
    [InlineData("private static bool CanRun => true;")]
    [InlineData("private bool? CanRun => true;")]
    [InlineData("private bool CanRun(int arg = 0) => true;")]
    [InlineData("private Task<bool> CanRun() => Task.FromResult(true);")]
    [InlineData("private bool CanRun { set { } }")]
    public void InvalidAvailabilityReportsDiagnosticAtTheTool(string member)
    {
        var source = Source.Replace("[WebMcpToolAttribute]", """[WebMcpTool(EnabledWhen = "CanRun")]""", StringComparison.Ordinal)
            .Replace("public static Example? Instance;", member + " public static Example? Instance;", StringComparison.Ordinal);

        var result = CreateDriver().RunGenerators(Compilation(source)).GetRunResult();

        var diagnostic = Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "WMCP013");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("AddAsync", diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan));
    }

    private static GeneratorDriver CreateDriver() => CSharpGeneratorDriver.Create(
        [new ToolGenerator().AsSourceGenerator()],
        driverOptions: new GeneratorDriverOptions(default, trackIncrementalGeneratorSteps: true));

    private static CSharpCompilation Compilation(string source)
    {
        var assemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(ComponentBase).Assembly.Location).Append(typeof(IWebMcpComponent).Assembly.Location)
            .Distinct(StringComparer.Ordinal);

        return CSharpCompilation.Create("ToolFixture", [CSharpSyntaxTree.ParseText(source)],
            assemblies.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }
}
