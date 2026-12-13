using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Dottor.AspNetCore.Components.WebMCP;

internal sealed partial class ToolOwnership(IWebMcpRegistry registry, ILogger logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<WebMcpToolDescriptor, IAsyncDisposable> leases = [];
    private readonly Dictionary<WebMcpToolDescriptor, WebMcpToolBinding> desired = [];
    private readonly List<WebMcpToolDescriptor> added = [];
    private readonly ConcurrentDictionary<string, WebMcpRegistry.Registration> retiring = new();
    private bool disposed;
    private object? currentOwner;

    internal async Task UpdateAsync(IReadOnlyList<WebMcpToolBinding> bindings, object? owner = null)
    {
        await gate.WaitAsync();
        try
        {
            if (disposed)
                return;

            if (!ReferenceEquals(owner, currentOwner))
            {
                await RemoveAllAsync();
                currentOwner = owner;
            }

            WebMcpRegistry? batch = null;
            try
            {
                desired.Clear();
                for (var index = 0; index < bindings.Count; index++)
                {
                    var binding = bindings[index];
                    if (binding.IsAvailable?.Invoke() is not false && !desired.TryAdd(binding.Descriptor, binding))
                        throw new InvalidOperationException("Duplicate WebMCP tool descriptor.");
                }

                // Dictionary removal preserves its active enumerators on supported .NET versions.
                foreach (var (descriptor, lease) in leases)
                {
                    if (desired.ContainsKey(descriptor))
                        continue;

                    leases.Remove(descriptor);
                    await RetireAsync(lease);
                }

                foreach (var (descriptor, binding) in desired)
                {
                    if (leases.ContainsKey(descriptor))
                        continue;

                    if (batch is null && registry is WebMcpRegistry browserRegistry)
                    {
                        batch = browserRegistry;
                        batch.BeginUpdate();
                    }

                    leases.Add(descriptor, await registry.RegisterToolAsync(descriptor, binding.Handler));
                    added.Add(descriptor);
                }
            }
            catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException
                or OperationCanceledException or ArgumentException or System.Text.Json.JsonException)
            {
                foreach (var descriptor in added)
                {
                    leases.Remove(descriptor, out var lease);
                    await lease!.DisposeAsync();
                }

                LogRegistrationFailure(logger, exception.GetType().Name);
            }
            finally
            {
                added.Clear();
                if (batch is not null)
                    await batch.EndUpdateAsync();
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async ValueTask RetireAsync(IAsyncDisposable lease)
    {
        if (lease is WebMcpRegistry.Registration registration)
        {
            retiring.TryAdd(registration.Id, registration);
            await registration.RetireAsync(released => retiring.TryRemove(released.Id, out _));
        }
        else
            await lease.DisposeAsync();
    }

    private async ValueTask RemoveAllAsync()
    {
        foreach (var lease in leases.Values)
            await lease.DisposeAsync();
        leases.Clear();

        foreach (var registration in retiring.Values)
            await registration.DisposeAsync();
        retiring.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            disposed = true;
            await RemoveAllAsync();
        }
        finally
        {
            gate.Release();
        }
    }

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "WebMCP component registration failed ({ExceptionType}).")]
    private static partial void LogRegistrationFailure(ILogger logger, string exceptionType);
}
