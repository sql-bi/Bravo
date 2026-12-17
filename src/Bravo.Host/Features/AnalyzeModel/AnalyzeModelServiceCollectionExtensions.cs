using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Features.AnalyzeModel;

internal static class AnalyzeModelServiceCollectionExtensions
{
    public static IServiceCollection AddAnalyzeModel(this IServiceCollection services)
    {
        services.AddExceptionHandler<AnalyzeModelExceptionHandler>();

        return services;
    }
}
