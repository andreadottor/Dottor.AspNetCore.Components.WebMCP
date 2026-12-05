using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Dottor.AspNetCore.Components.WebMCP;

internal sealed partial class ToolOwnership(IWebMcpRegistry registry, ILogger logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private IReadOnlyList<WebMcpToolDescriptor> descriptors = [];
    private readonly List<IAsyncDisposable> leases = [];
    private readonly List<WebMcpRegistry.Registration> retiring = [];
    private bool disposed;
    private object? currentOwner;

    internal async Task UpdateAsync(IReadOnlyList<WebMcpToolBinding> bindings, object? owner = null)
    {
        await gate.WaitAsync();
        try
        {
            retiring.RemoveAll(registration => !registration.HasActiveInvocations);
            if (disposed || (ReferenceEquals(owner, currentOwner) &&
                bindings.Select(binding => binding.Descriptor).SequenceEqual(descriptors)))
                return;

            await RemoveAsync(cancelActive: !ReferenceEquals(owner, currentOwner));
            try
            {
                foreach (var binding in bindings)
                    leases.Add(await registry.RegisterToolAsync(binding.Descriptor, binding.Handler));
                descriptors = bindings.Select(binding => binding.Descriptor).ToArray();
                currentOwner = owner;
            }
            catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException
                or OperationCanceledException or ArgumentException or System.Text.Json.JsonException)
            {
                await RemoveAsync();
                LogRegistrationFailure(logger, exception.GetType().Name);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async ValueTask RemoveAsync(bool cancelActive = true)
    {
        foreach (var lease in leases)
        {
            if (!cancelActive && lease is WebMcpRegistry.Registration registration)
            {
                await registration.RetireAsync();
                if (registration.HasActiveInvocations)
                    retiring.Add(registration);
            }
            else
                await lease.DisposeAsync();
        }
        leases.Clear();
        if (cancelActive)
        {
            foreach (var registration in retiring)
                await registration.DisposeAsync();
            retiring.Clear();
        }

        descriptors = [];
        currentOwner = null;
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            disposed = true;
            await RemoveAsync();
        }
        finally
        {
            gate.Release();
        }
    }

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "WebMCP component registration failed ({ExceptionType}).")]
    private static partial void LogRegistrationFailure(ILogger logger, string exceptionType);
}
