using Bravo.Core.AnalysisServices.Servers;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.AnalysisServices;

internal static class AnalysisServicesServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="AnalysisServicesModelProvider"/>. The program that runs the host must add an
    /// <see cref="IAnalysisServicesEngineClient"/>.
    /// </summary>
    public static IServiceCollection AddAnalysisServices(this IServiceCollection services)
    {
        services.AddSingleton<AnalysisServicesModelProvider>();

        return services;
    }
}
