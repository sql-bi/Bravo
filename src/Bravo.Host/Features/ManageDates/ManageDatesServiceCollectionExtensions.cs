using Bravo.Core.Features.ManageDates;
using Bravo.Core.Files;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Features.ManageDates;

internal static class ManageDatesServiceCollectionExtensions
{
    /// <summary>
    /// Adds the date templates. The program that runs the host must add an <see cref="IFileLauncher"/> and an
    /// <see cref="IFilePicker"/>.
    /// </summary>
    public static IServiceCollection AddManageDates(this IServiceCollection services)
    {
        services.AddSingleton<CustomDateTemplateReader>();
        services.AddSingleton<DateTemplateProvider>();
        services.AddSingleton<OrganizationDateTemplates>();
        services.AddSingleton<UserDateTemplates>();
        // This runs when a request first needs the connection. By then the server has started, so it has an address.
        services.AddSingleton(provider =>
            TemplateEditorConnection.Create(provider.GetRequiredService<IServer>().Address));

        return services;
    }
}
