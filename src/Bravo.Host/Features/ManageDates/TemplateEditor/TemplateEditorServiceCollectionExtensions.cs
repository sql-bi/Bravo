using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Features.ManageDates.TemplateEditor;

internal static class TemplateEditorServiceCollectionExtensions
{
    public static IServiceCollection AddTemplateEditor(this IServiceCollection services)
    {
        services.Configure<AuthenticationOptions>(options =>
        {
            options.AddScheme<TemplateEditorAuthenticationHandler>(
                TemplateEditorAuthenticationHandler.SchemeName,
                displayName: null);
        });

        return services;
    }
}
