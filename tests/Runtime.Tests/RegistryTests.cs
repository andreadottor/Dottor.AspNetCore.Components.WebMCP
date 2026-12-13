using System.Text.Json;
using Dottor.AspNetCore.Components.WebMCP;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace WebMcp.Tests;

public sealed class RegistryTests
{
    private static readonly WebMcpToolDescriptor Descriptor = new("answer", "Returns the answer.", """{"type":"object"}""");
    private static readonly JsonElement Empty = GeneratedToolJson.ParseSchema("{}");

    [Theory]
    [InlineData(null)]
    [InlineData("""{"type":"integer","minimum":0}""")]
    public async Task TypedRegistrationUsesResultMetadataUnlessOverridden(string? schema)
    {
        await using var container = Services(new Browser(true));
        await using var scope = container.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IWebMcpRegistry>();
        await using var lease = await registry.RegisterToolAsync(Descriptor with { OutputSchema = schema },
            (_, _) => ValueTask.FromResult(42), GeneratedToolJson.Scalar<JsonElement>(), GeneratedToolJson.Scalar<int>());

        var registered = Assert.Single(registry.GetTools());
        using var output = JsonDocument.Parse(registered.OutputSchema!);
        Assert.Equal("integer", output.RootElement.GetProperty("type").GetString());
        if (schema is not null)
            Assert.Equal(schema, registered.OutputSchema);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("true")]
    public async Task RejectsNonObjectOutputSchemasBeforeRegistration(string schema)
    {
        var browser = new Browser(true);
        await using var container = Services(browser);
        await using var scope = container.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IWebMcpRegistry>();

        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            registry.RegisterToolAsync(Descriptor with { OutputSchema = schema }, Answer).AsTask());

        Assert.Equal("OutputSchema", error.ParamName);
        Assert.Empty(browser.Registrations);
        Assert.Empty(registry.GetTools());
    }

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
        var browser = new Browser(true)
        {
            PauseRegistration = new(TaskCreationOptions.RunContinuationsAsynchronously)
        };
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

        try
        {
            await browser.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.All(attempts, attempt => Assert.False(attempt.IsCompleted));
        }
        finally
        {
            browser.PauseRegistration.SetResult();
        }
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
    public async Task DisposalClosesEveryRegistrationBeforeWaitingForBrowserCleanup()
    {
        var browser = new Browser(true);
        await using var container = Services(browser);
        var scope = container.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IWebMcpRegistry>();
        await registry.RegisterToolAsync(Descriptor, Answer);
        await registry.RegisterToolAsync(Descriptor with { Name = "other" }, Answer);
        browser.PauseRemoval = new(TaskCreationOptions.RunContinuationsAsynchronously);

        var disposal = scope.DisposeAsync().AsTask();
        try
        {
            await browser.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Empty(registry.GetTools());
            foreach (var name in new[] { "answer", "other" })
                await Assert.ThrowsAsync<WebMcpExecutionException>(() => registry.InvokeAsync(name, Empty).AsTask());
        }
        finally
        {
            browser.PauseRemoval.SetResult();
            await disposal.WaitAsync(TimeSpan.FromSeconds(5));
        }
        Assert.Empty(browser.Registrations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisconnectedRemovalIsRetriedAfterReconnect(bool disposeRegistry)
    {
        var browser = new Browser(true);
        await using var container = Services(browser);
        await using var scope = container.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IWebMcpRegistry>();
        var lease = await registry.RegisterToolAsync(Descriptor, Answer);
        browser.Disconnected = true;
        await lease.DisposeAsync();
        Assert.Empty(registry.GetTools());
        Assert.Single(browser.Registrations);

        browser.Disconnected = false;
        if (disposeRegistry)
            await ((IAsyncDisposable)registry).DisposeAsync();
        else
            Assert.True(await registry.IsSupportedAsync());
        Assert.Empty(browser.Registrations);
    }

    [Fact]
    public async Task RepeatedRegistrationRevokesEachLeaseWithoutAffectingItsReplacement()
    {
        var browser = new Browser(true);
        await using var container = Services(browser);
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        var lease = await registry.RegisterToolAsync(Descriptor, Answer);
        for (var index = 0; index < 64; index++)
        {
            await lease.DisposeAsync();
            Assert.Empty(browser.Registrations);
            var replacement = await registry.RegisterToolAsync(Descriptor, Answer);
            await lease.DisposeAsync();
            Assert.Single(browser.Registrations);
            Assert.Equal(42, (await registry.InvokeAsync("answer", Empty)).GetInt32());
            lease = replacement;
        }
        await lease.DisposeAsync();
        Assert.Empty(browser.Registrations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetiredRegistrationKeepsItsBridgeOnlyUntilActiveExecutionEnds(bool disposeScope)
    {
        var browser = new Browser(true);
        await using var container = Services(browser);
        await using var scope = container.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IWebMcpRegistry>();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = (WebMcpRegistry.Registration)await registry.RegisterToolAsync(Descriptor, async (_, token) =>
        {
            await finish.Task.WaitAsync(token);
            return await Answer(Empty, token);
        });
        var invocation = registration.Execute("running", "{}");
        WebMcpRegistry.Registration? released = null;
        await registration.RetireAsync(value => released = value);
        Assert.Empty(browser.Registrations);
        Assert.Same(registration, registration.Reference.Value);
        Assert.Null(released);
        Assert.Equal("1Tool unavailable.", await registration.Execute("late", "{}"));

        await using var replacement = await registry.RegisterToolAsync(Descriptor, Answer);
        if (disposeScope)
            await ((IAsyncDisposable)registry).DisposeAsync();
        else
            finish.SetResult();

        Assert.Equal(disposeScope ? "2" : "042", await invocation.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Same(registration, released);
        Assert.Throws<ObjectDisposedException>(() => registration.Reference.Value);
        if (!disposeScope)
            Assert.Equal(42, (await registry.InvokeAsync("answer", Empty)).GetInt32());
    }

    [Theory]
    [InlineData("dispose")]
    [InlineData("replace")]
    [InlineData("disable")]
    public async Task ReadySnapshotWaitsForAllPreviousToolsToBeRemoved(string change)
    {
        var browser = new Browser(true);
        await using var container = Services(browser);
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        await using var previous = new ToolOwnership(registry, logger);
        await using var next = new ToolOwnership(registry, logger);
        var owner = new object();
        await previous.UpdateAsync([
            new(Descriptor with { Name = "first" }, Answer),
            new(Descriptor with { Name = "second" }, Answer),
            new(Descriptor with { Name = "third" }, Answer)
        ], owner);
        browser.ReadySnapshots.Clear();

        // Queue the new tool between the first and second removals on the registry gate.
        browser.PauseRemoval = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var removing = change switch
        {
            "dispose" => previous.DisposeAsync().AsTask(),
            "replace" => previous.UpdateAsync([], new object()),
            _ => previous.UpdateAsync([], owner)
        };
        await browser.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var registering = next.UpdateAsync([new(Descriptor, Answer)]);
        browser.PauseRemoval.SetResult();
        await Task.WhenAll(removing, registering).WaitAsync(TimeSpan.FromSeconds(5));

        var snapshot = Assert.Single(browser.ReadySnapshots);
        Assert.Equal(Assert.Single(browser.Registrations), Assert.Single(snapshot));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AvailabilityRetiresOnlyItsOwnLeaseAndDisposalCancelsRetiredInvocations(bool disposeOwner)
    {
        var browser = new Browser(true);
        await using var container = Services(browser);
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        await using var owner = new ToolOwnership(registry, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        var enabled = true;
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var conditional = new WebMcpToolBinding(Descriptor with { Name = "conditional" }, async (_, token) =>
        {
            entered.SetResult();
            await finish.Task.WaitAsync(token);
            return GeneratedToolJson.Null;
        }) { IsAvailable = () => enabled };
        WebMcpToolBinding[] tools = [new(Descriptor, Answer), conditional];

        await owner.UpdateAsync([tools[0]]);
        var originalRegistration = Assert.Single(browser.Registrations);
        await owner.UpdateAsync(tools);
        var invocation = registry.InvokeAsync("conditional", Empty).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        enabled = false;
        await owner.UpdateAsync(tools);
        await owner.UpdateAsync(tools);
        Assert.Equal(originalRegistration, Assert.Single(browser.Registrations));
        Assert.False(invocation.IsCompleted);
        await Assert.ThrowsAsync<WebMcpExecutionException>(() => registry.InvokeAsync("conditional", Empty).AsTask());

        if (disposeOwner)
        {
            await owner.DisposeAsync();
            Assert.Empty(browser.Registrations);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => invocation.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        else
        {
            enabled = true;
            await owner.UpdateAsync(tools);
            Assert.Equal(2, browser.Registrations.Count);
            Assert.Contains(originalRegistration, browser.Registrations);
            finish.SetResult();
            Assert.Equal(JsonValueKind.Null, (await invocation.WaitAsync(TimeSpan.FromSeconds(5))).ValueKind);
            Assert.Equal(42, (await registry.InvokeAsync("answer", Empty)).GetInt32());
        }
    }

    [Fact]
    public async Task BrowserCancellationImmediatelyAfterDispatchReachesTheHandler()
    {
        await using var container = Services(new Browser(true));
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        await using var lease = await registry.RegisterToolAsync(Descriptor, async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return GeneratedToolJson.Null;
        });
        var registration = (WebMcpRegistry.Registration)lease;
        var invocation = registration.Execute("running", "{}");
        registration.Cancel("running");
        Assert.Equal("2", await invocation.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task DisposalReleasesTheBridgeEvenIfTheHandlerIgnoresCancellation()
    {
        await using var container = Services(new Browser(true));
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = (WebMcpRegistry.Registration)await registry.RegisterToolAsync(Descriptor, async (_, _) =>
        {
            await finish.Task;
            return GeneratedToolJson.Null;
        });

        var invocation = registration.Execute("running", "{}");
        try
        {
            await registration.DisposeAsync();
            Assert.False(invocation.IsCompleted);
            Assert.Throws<ObjectDisposedException>(() => registration.Reference.Value);
        }
        finally
        {
            finish.TrySetResult();
        }
        Assert.Equal("2", await invocation.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(1, 0, "Invalid tool arguments.")]
    [InlineData(0, 1, "Tool result is invalid or exceeds the size limit.")]
    public async Task LocalPayloadLimitsCountUtf8Bytes(int inputExtra, int outputExtra, string? error)
    {
        await using var container = Services(new Browser(false));
        var registry = container.GetRequiredService<IWebMcpRegistry>();
        // The text contains two bytes per character in UTF-8. Include the JSON delimiters.
        var input = GeneratedToolJson.ParseSchema("{\"value\":\"" + new string('é', (32 * 1024 - 12) / 2) +
            new string('x', inputExtra) + "\"}");
        var output = GeneratedToolJson.ParseSchema("\"" + new string('é', (256 * 1024 - 2) / 2) +
            new string('x', outputExtra) + "\"");
        var called = false;
        await using var lease = await registry.RegisterToolAsync(Descriptor, (_, _) =>
        {
            called = true;
            return ValueTask.FromResult(output);
        });

        if (error is null)
            Assert.Equal(output.GetString(), (await registry.InvokeAsync("answer", input)).GetString());
        else
            Assert.Equal(error, (await Assert.ThrowsAsync<WebMcpExecutionException>(
                () => registry.InvokeAsync("answer", input).AsTask())).Message);
        Assert.Equal(inputExtra == 0, called);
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
        public bool Disconnected { get; set; }
        public TaskCompletionSource? PauseRegistration { get; set; }
        public TaskCompletionSource? PauseRemoval { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HashSet<string> Registrations { get; } = [];
        public List<string[]> ReadySnapshots { get; } = [];

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
            Complete<T>(identifier, args, default);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args)
            => Complete<T>(identifier, args, cancellationToken);

        private async ValueTask<T> Complete<T>(string identifier, object?[]? args, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Disconnected)
                throw new JSDisconnectedException("The circuit is disconnected.");
            if (identifier == "register")
            {
                Registrations.Add((string)args![0]!);
                if (PauseRegistration is { } registration)
                {
                    Entered.TrySetResult();
                    await registration.Task.WaitAsync(TimeSpan.FromSeconds(10));
                }
            }

            if (identifier == "remove" && PauseRemoval is { } removal)
            {
                Entered.TrySetResult();
                await removal.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }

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
                case "finishUpdate":
                    ReadySnapshots.Add(Registrations.ToArray());
                    return default!;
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
