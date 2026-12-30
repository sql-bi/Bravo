using Bravo.Core.Features.FormatDax;
using Dax.Formatter;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Features.FormatDax;

internal static class FormatDaxServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="DaxFormatter"/> and <see cref="MeasureUpdates"/>. The program that runs the host must add an
    /// <see cref="IDaxFormatterClient"/>, so that a test can't call the real service by mistake.
    /// </summary>
    public static IServiceCollection AddFormatDax(this IServiceCollection services)
    {
        services.AddSingleton<DaxFormatter>();
        services.AddSingleton<MeasureUpdates>();

        return services;
    }
}
