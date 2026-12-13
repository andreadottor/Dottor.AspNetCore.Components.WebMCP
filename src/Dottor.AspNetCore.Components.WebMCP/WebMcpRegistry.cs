using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Dottor.AspNetCore.Components.WebMCP;

internal sealed partial class WebMcpRegistry(IJSRuntime js, ILogger<WebMcpRegistry> logger)
    : IWebMcpRegistry, IAsyncDisposable
{
    private const int MaxInputBytes = 32 * 1024;
    private const int MaxOutputBytes = 256 * 1024;
    private readonly ConcurrentDictionary<string, Registration> tools = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Registration> retired = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim gate = new(1);
    private readonly HashSet<string> pendingRemovals = [];
    private readonly ILogger<WebMcpRegistry> log = logger;
    private IJSObjectReference? module;
    private bool disposed;
    private int pendingUpdates;
    private string? batchId;

    public async ValueTask<bool> IsSupportedAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var adapter = await GetModuleAsync(cancellationToken);
            return cancellationToken.CanBeCanceled
                ? await adapter.InvokeAsync<bool>("isSupported", cancellationToken)
                : await adapter.InvokeAsync<bool>("isSupported");
        }
        catch (JSDisconnectedException)
        {
            return false;
        }
        finally
        {
            gate.Release();
        }
    }

    // Removals from the previous route can overlap registrations from the new one.
    // Count both, but only finish a browser batch if a registration actually started one.
    internal void BeginUpdate() => Interlocked.Increment(ref pendingUpdates);

    internal async ValueTask EndUpdateAsync()
    {
        if (Interlocked.Decrement(ref pendingUpdates) != 0)
            return;

        await gate.WaitAsync();
        try
        {
            if (Volatile.Read(ref pendingUpdates) == 0 && batchId is { } id)
            {
                batchId = null;
                if (!disposed && module is not null)
                    await module.InvokeVoidAsync("finishUpdate", id);
            }
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or OperationCanceledException)
        {
            LogFailure(log, exception.GetType().Name);
        }
        finally
        {
            gate.Release();
        }
    }

    public async ValueTask<IAsyncDisposable> RegisterToolAsync(
        WebMcpToolDescriptor descriptor, WebMcpHandler handler, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(handler);
        if (!IsValidName(descriptor.Name) || string.IsNullOrWhiteSpace(descriptor.Description))
            throw new ArgumentException("A valid name and description are required.", nameof(descriptor));

        ValidateSchema(descriptor.InputSchema, nameof(descriptor.InputSchema));
        if (descriptor.OutputSchema is not null)
            ValidateSchema(descriptor.OutputSchema, nameof(descriptor.OutputSchema));

        await gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (tools.ContainsKey(descriptor.Name))
                throw new InvalidOperationException($"A tool named '{descriptor.Name}' is already registered.");

            var adapter = await GetModuleAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var registration = new Registration(this, descriptor, handler);
            try
            {
                if (Volatile.Read(ref pendingUpdates) > 0)
                    batchId ??= registration.Id;

                object?[] arguments = [registration.Id, descriptor.Name, descriptor.Description,
                    descriptor.InputSchema, descriptor.ReadOnlyHint, descriptor.ConsequentialHint, registration.Reference,
                    MaxInputBytes, js is not IJSInProcessRuntime, descriptor.Title, descriptor.OutputSchema,
                    descriptor.UntrustedContentHint, descriptor.Debugging, batchId];
                if (cancellationToken.CanBeCanceled)
                    await adapter.InvokeVoidAsync("register", cancellationToken, arguments);
                else
                    await adapter.InvokeVoidAsync("register", arguments);
                cancellationToken.ThrowIfCancellationRequested();
                tools.TryAdd(descriptor.Name, registration);
                return registration;
            }
            catch
            {
                registration.Close();
                await ForgetBrowserToolAsync(registration.Id);
                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private static void ValidateSchema(string json, string name)
    {
        using var schema = JsonDocument.Parse(json);
        if (schema.RootElement.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("The schema must be a JSON object.", name);
    }

    internal static bool IsValidName(string? name) =>
        name is { Length: > 0 and <= 128 } &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    public IReadOnlyList<WebMcpToolDescriptor> GetTools() =>
        tools.Values.Select(tool => tool.Descriptor).OrderBy(tool => tool.Name, StringComparer.Ordinal).ToArray();

    public ValueTask<JsonElement> InvokeAsync(string name, JsonElement input, CancellationToken cancellationToken = default) =>
        tools.TryGetValue(name, out var registration)
            ? registration.ExecuteAsync(input, cancellationToken)
            : ValueTask.FromException<JsonElement>(new WebMcpExecutionException("Tool unavailable."));

    private async ValueTask<IJSObjectReference> GetModuleAsync(CancellationToken cancellationToken)
    {
        const string modulePath = "./_content/Dottor.AspNetCore.Components.WebMCP/webmcp.js";
        try
        {
            module ??= cancellationToken.CanBeCanceled
                ? await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, modulePath)
                : await js.InvokeAsync<IJSObjectReference>("import", modulePath);
        }
        catch (JSDisconnectedException)
        {
            module = null;
            throw;
        }
        foreach (var id in pendingRemovals.ToArray())
            await ForgetBrowserToolAsync(id, cancellationToken);
        return module;
    }

    private async ValueTask ForgetBrowserToolAsync(string id, CancellationToken cancellationToken = default)
    {
        if (module is null)
            return;

        try
        {
            if (cancellationToken.CanBeCanceled)
                await module.InvokeVoidAsync("remove", cancellationToken, id);
            else
                await module.InvokeVoidAsync("remove", id);
            pendingRemovals.Remove(id);
        }
        catch (JSDisconnectedException)
        {
            pendingRemovals.Add(id);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            pendingRemovals.Add(id);
            throw;
        }
        catch (Exception exception) when (exception is JSException or OperationCanceledException)
        {
            pendingRemovals.Add(id);
            LogFailure(log, exception.GetType().Name);
        }
    }

    private async ValueTask RemoveAsync(Registration registration, Action<Registration>? onReleased = null)
    {
        await gate.WaitAsync();
        try
        {
            if (onReleased is not null && !disposed)
                retired.TryAdd(registration.Id, registration);

            registration.Close(cancelActive: onReleased is null || disposed, onReleased);
            if (tools.TryRemove(new KeyValuePair<string, Registration>(registration.Descriptor.Name, registration)))
                await ForgetBrowserToolAsync(registration.Id);
        }
        finally
        {
            gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (disposed)
                return;

            disposed = true;
            foreach (var registration in tools.Values)
                registration.Close();
            foreach (var registration in retired.Values)
                registration.Close();
            retired.Clear();

            var removals = pendingRemovals.Concat(tools.Values.Select(registration => registration.Id)).ToArray();
            tools.Clear();
            foreach (var id in removals)
                await ForgetBrowserToolAsync(id);
            pendingRemovals.Clear();
            if (module is not null)
            {
                try { await module.DisposeAsync(); }
                catch (JSDisconnectedException) { }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "WebMCP operation failed ({ExceptionType}).")]
    private static partial void LogFailure(ILogger logger, string exceptionType);

    internal sealed class Registration : IAsyncDisposable
    {
        private readonly WebMcpRegistry owner;
        private readonly WebMcpHandler handler;
        private readonly Dictionary<string, Invocation> active = new(StringComparer.Ordinal);
        private readonly object sync = new();
        private bool closed;
        private Action<Registration>? onReleased;

        [DynamicDependency(nameof(Execute), typeof(Registration))]
        [DynamicDependency(nameof(Cancel), typeof(Registration))]
        internal Registration(WebMcpRegistry owner, WebMcpToolDescriptor descriptor, WebMcpHandler handler)
        {
            this.owner = owner;
            this.handler = handler;
            Descriptor = descriptor;
            Reference = DotNetObjectReference.Create(this);
        }

        internal string Id { get; } = Guid.NewGuid().ToString("N");
        internal WebMcpToolDescriptor Descriptor { get; }
        internal DotNetObjectReference<Registration> Reference { get; }

        [JSInvokable]
        public async Task<string> Execute(string id, string json)
        {
            if (Encoding.UTF8.GetByteCount(json) > MaxInputBytes)
                return "1Input exceeds the size limit.";

            try
            {
                using var document = JsonDocument.Parse(json);
                var result = await ExecuteAsync(document.RootElement, CancellationToken.None, id);
                return "0" + result.GetRawText();
            }
            catch (OperationCanceledException)
            {
                return "2";
            }
            catch (JsonException)
            {
                return "1Invalid JSON arguments.";
            }
            catch (WebMcpExecutionException exception)
            {
                return "1" + exception.Message;
            }
        }

        [JSInvokable]
        public void Cancel(string id)
        {
            lock (sync)
            {
                if (active.TryGetValue(id, out var invocation))
                    invocation.Cancel();
            }
        }

        internal async ValueTask<JsonElement> ExecuteAsync(JsonElement input, CancellationToken token, string? id = null)
        {
            var invocationId = id ?? Guid.NewGuid().ToString("N");
            using var source = CancellationTokenSource.CreateLinkedTokenSource(token);
            var invocation = new Invocation(source);
            lock (sync)
            {
                if (closed || !active.TryAdd(invocationId, invocation))
                    throw new WebMcpExecutionException("Tool unavailable.");
            }

            try
            {
                return await RunHandlerAsync(input, source.Token);
            }
            finally
            {
                lock (sync)
                {
                    active.Remove(invocationId);
                    if (closed && active.Count == 0)
                        ReleaseBridge();
                }

                try { await invocation.Cancellation; }
                catch (Exception exception) { LogFailure(owner.log, exception.GetType().Name); }
            }
        }

        private async ValueTask<JsonElement> RunHandlerAsync(JsonElement input, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                if (input.ValueKind != JsonValueKind.Object || Encoding.UTF8.GetByteCount(input.GetRawText()) > MaxInputBytes)
                    throw new WebMcpInputException();

                var result = await handler(input, token);
                token.ThrowIfCancellationRequested();
                if (result.ValueKind == JsonValueKind.Undefined ||
                    Encoding.UTF8.GetByteCount(result.GetRawText()) > MaxOutputBytes)
                    throw new WebMcpExecutionException("Tool result is invalid or exceeds the size limit.");

                return result.Clone();
            }
            catch (Exception exception) when (exception is WebMcpInputException or JsonException)
            {
                throw new WebMcpExecutionException("Invalid tool arguments.");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (exception is not WebMcpExecutionException)
            {
                LogFailure(owner.log, exception.GetType().Name);
                throw new WebMcpExecutionException("Tool execution failed.");
            }
        }

        internal void Close(bool cancelActive = true, Action<Registration>? onReleased = null)
        {
            lock (sync)
            {
                closed = true;
                this.onReleased ??= onReleased;
                if (cancelActive)
                {
                    foreach (var invocation in active.Values)
                        invocation.Cancel();
                }

                if (cancelActive || active.Count == 0)
                    ReleaseBridge();
            }
        }

        private void ReleaseBridge()
        {
            Reference.Dispose();
            owner.retired.TryRemove(Id, out _);
            var released = onReleased;
            onReleased = null;
            released?.Invoke(this);
        }

        private sealed class Invocation(CancellationTokenSource source)
        {
            private Task? cancellation;
            internal Task Cancellation => cancellation ?? Task.CompletedTask;
            internal void Cancel() => cancellation ??= source.CancelAsync();
        }

        internal ValueTask RetireAsync(Action<Registration> onReleased) => owner.RemoveAsync(this, onReleased);

        public ValueTask DisposeAsync() => owner.RemoveAsync(this);
    }
}
