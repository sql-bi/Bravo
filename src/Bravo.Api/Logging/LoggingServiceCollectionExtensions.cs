using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Bravo.Api.Logging;

internal static class LoggingServiceCollectionExtensions
{
    // The application's root namespace. Every log category that belongs to the application starts with it.
    private const string ApplicationCategory = "Bravo";

    public static IServiceCollection AddApiLogging(this IServiceCollection services)
    {
        services.AddOptions<LogBufferOptions>();
        services.AddSingleton<LogBuffer>();

        // At the Information level, ASP.NET Core and HttpClient log every request with its URL, and the query
        // string can contain values that must not be logged. Log libraries at Warning and above, and the
        // application's own categories at Information and above. The levels are set here because GET /log
        // returns whatever is logged.
        services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Warning);
            logging.AddFilter(ApplicationCategory, LogLevel.Information);
        });
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, MemoryLoggerProvider>());

        return services;
    }
}
