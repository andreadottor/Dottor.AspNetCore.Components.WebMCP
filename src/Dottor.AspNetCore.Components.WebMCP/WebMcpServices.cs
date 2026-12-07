using Dottor.AspNetCore.Components.WebMCP;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Configures WebMCP services for Blazor.
/// </summary>
public static class WebMcpServices
{
    /// <summary>
    /// Adds a registry scoped to a Blazor circuit or client application.
    /// </summary>
    public static IServiceCollection AddWebMcp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IWebMcpRegistry, WebMcpRegistry>();
        return services;
    }
}
