using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Desktop.Diagnostics;

internal static class DiagnosticsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the log that <c>Program.Main</c> opened as the logging of the host: its logger factory, and its
    /// record buffer for <c>GET /log</c>.
    /// </summary>
    /// <remarks>
    /// The process therefore has one log, with the same level filters, from its start to its exit. Both are
    /// registered as instances, so the host does not dispose them: <c>Program.Main</c> disposes the log after the
    /// host.
    /// </remarks>
    public static IServiceCollection AddHostLog(this IServiceCollection services, HostLog log)
    {
        // ASP.NET Core starts the Activity of a request only if a logger is enabled at LogLevel.Critical or a
        // listener subscribes to its activities, and this logger factory is what enables it. Without it,
        // Activity.Current is null while a request is handled: the log records of the request have no trace ID,
        // and the traceId of a problem details response is HttpContext.TraceIdentifier, not a W3C ID.
        // DesktopHostApiTests checks both.
        services.Replace(ServiceDescriptor.Singleton(log.Factory));
        services.AddSingleton(log.Buffer);

        return services;
    }
}
