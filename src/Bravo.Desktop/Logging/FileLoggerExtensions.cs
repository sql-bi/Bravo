using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Logging;

internal static class FileLoggerExtensions
{
    /// <summary>
    /// Adds a file logger to the factory.
    /// </summary>
    /// <param name="builder">The <see cref="ILoggingBuilder"/> to use.</param>
    /// <param name="configure">A delegate to configure the <see cref="FileLoggerOptions"/>.</param>
    public static ILoggingBuilder AddFile(this ILoggingBuilder builder, Action<FileLoggerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        // Register the provider as its own type as well, so that the application can get the log file path
        // from it.
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.TryAddSingleton<FileLoggerProvider>();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, FileLoggerProvider>(
            services => services.GetRequiredService<FileLoggerProvider>()));
        builder.Services.Configure(configure);

        return builder;
    }
}
