using System.Text.Json;
using Dottor.AspNetCore.Components.WebMCP;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace WebMcp.Tests;

public sealed class RegistryTests
{
    private static readonly WebMcpToolDescriptor Descriptor = new("answer", "Returns the answer.", """{"type":"object"}""");
    private static readonly JsonElement Empty = GeneratedToolJson.ParseSchema("{}");

    [Fact]
    public async Task UnsupportedBrowserStillExecutesLocalToolsAndDisposalRevokesThem()
    {
        var browser = new Browser(false);
        await using var container = Services(browser);
        await using var scope = container.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IWebMcpRegistry>();

        Assert.False(await registry.IsSupportedAsync());
        var lease = await registry.RegisterToolAsync(Descriptor, Answer);
        Assert.Equal(42, (await registry.InvokeAsync("answer", Empty)).GetInt32());
        await lease.DisposeAsync();
        await lease.DisposeAsync();

        Assert.Equal("Tool unavailable.", (await Assert.ThrowsAsync<WebMcpExecutionException>(
            () => registry.InvokeAsync("answer", Empty).AsTask())).Message);
        Assert.Empty(registry.GetTools());
        Assert.Equal(1, browser.Imports);
    }

    [Fact]
    public async Task ConcurrentDuplicateRegistrationHasOneOwnerPerScope()
    {
        var browser = new Browser(true);
        await using var container = Services(browser);
        await using var first = container.CreateAsyncScope();
        await using var second = container.CreateAsyncScope();
        var registry = first.ServiceProvider.GetRequiredService<IWebMcpRegistry>();
        var other = second.ServiceProvider.GetRequiredService<IWebMcpRegistry>();
        var attempts = Enumerable.Range(0, 8).Select(async _ =>
        {
            try { return await registry.RegisterToolAsync(Descriptor, Answer); }
            catch (InvalidOperationException) { return null; }
        }).ToArray();

        var winner = Assert.Single((await Task.WhenAll(attempts)).OfType<IAsyncDisposable>());
        await using var otherLease = await other.RegisterToolAsync(Descriptor,
            (_, _) => ValueTask.FromResult(GeneratedToolJson.ParseSchema("7")));
        Assert.True(await registry.IsSupportedAsync());
        Assert.Equal(42, (await registry.InvokeAsync("answer", Empty)).GetInt32());
        Assert.Equal(7, (await other.InvokeAsync("answer", Empty)).GetInt32());
        await winner.DisposeAsync();
        Assert.Equal("answer", Assert.Single(other.GetTools()).Name);
        Assert.Equal(2, browser.Imports);
    }

    [Fact]
    public async Task RemovingToolCancelsInFlightLocalInvocation()
    {
        await using var container = Services(new Browser(true));
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lease = await registry.RegisterToolAsync(Descriptor, async (_, token) =>
        {
            entered.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return GeneratedToolJson.Null;
        });

        var invocation = registry.InvokeAsync("answer", Empty).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await lease.DisposeAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => invocation.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task InvalidInputAndApplicationErrorAreSanitized()
    {
        await using var container = Services(new Browser(false));
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        await using var lease = await registry.RegisterToolAsync(Descriptor, (_, _) =>
            throw new InvalidOperationException("Internal customer data"));

        var invalid = await Assert.ThrowsAsync<WebMcpExecutionException>(
            () => registry.InvokeAsync("answer", GeneratedToolJson.ParseSchema("[]")).AsTask());
        Assert.Equal("Invalid tool arguments.", invalid.Message);
        var failure = await Assert.ThrowsAsync<WebMcpExecutionException>(
            () => registry.InvokeAsync("answer", Empty).AsTask());
        Assert.Equal("Tool execution failed.", failure.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelingModuleImportReleasesTheRegistryForRetry(bool register)
    {
        var browser = new Browser(true) { Block = "import" };
        await using var container = Services(browser);
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        using var cancellation = new CancellationTokenSource();

        Task operation = register
            ? registry.RegisterToolAsync(Descriptor, Answer, cancellation.Token).AsTask()
            : registry.IsSupportedAsync(cancellation.Token).AsTask();
        await browser.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(registry.GetTools());
        Assert.Empty(browser.Registrations);

        browser.Block = null;
        Assert.True(await registry.IsSupportedAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task CancelingPendingBrowserRegistrationRollsBackBeforeRetry()
    {
        var browser = new Browser(true) { Block = "register" };
        await using var container = Services(browser);
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        using var cancellation = new CancellationTokenSource();

        var operation = registry.RegisterToolAsync(Descriptor, Answer, cancellation.Token).AsTask();
        await browser.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(browser.Registrations);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(registry.GetTools());
        Assert.Empty(browser.Registrations);

        browser.Block = null;
        await using var lease = await registry.RegisterToolAsync(Descriptor, Answer).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(browser.Registrations);
        Assert.Equal(42, (await registry.InvokeAsync("answer", Empty)).GetInt32());
    }

    private static ValueTask<JsonElement> Answer(JsonElement input, CancellationToken token) =>
        ValueTask.FromResult(JsonSerializer.SerializeToElement(42, GeneratedToolJson.Scalar<int>()));

    private static ServiceProvider Services(Browser browser) =>
        new ServiceCollection().AddLogging().AddSingleton<IJSRuntime>(browser).AddWebMcp().BuildServiceProvider();

#pragma warning disable BL0016 // This test double performs no browser interop.
    private sealed class Browser(bool support) : IJSRuntime, IJSObjectReference
    {
        public int Imports { get; private set; }
        public string? Block { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HashSet<string> Registrations { get; } = [];

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
            Complete<T>(identifier, args, default);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args)
            => Complete<T>(identifier, args, cancellationToken);

        private async ValueTask<T> Complete<T>(string identifier, object?[]? args, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (identifier == "register")
                Registrations.Add((string)args![0]!);

            if (identifier == Block)
            {
                Entered.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).WaitAsync(TimeSpan.FromSeconds(10));
            }

            switch (identifier)
            {
                case "import":
                    Imports++;
                    return (T)(object)this;
                case "isSupported":
                    return (T)(object)support;
                case "register":
                    return default!;
                case "remove":
                    Registrations.Remove((string)args![0]!);
                    return default!;
                default:
                    throw new InvalidOperationException(identifier);
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

#pragma warning restore BL0016
}
