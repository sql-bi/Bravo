using Bravo.Core.Files;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Features.ExportData;

internal static class ExportDataServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="Exports"/>. The program that runs the host must add an <see cref="IFilePicker"/> and an
    /// <see cref="IFolderLauncher"/>.
    /// </summary>
    public static IServiceCollection AddExportData(this IServiceCollection services)
    {
        services.AddSingleton<Exports>();

        return services;
    }
}
