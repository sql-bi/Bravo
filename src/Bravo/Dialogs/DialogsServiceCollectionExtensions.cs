using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Dialogs;

internal static class DialogsServiceCollectionExtensions
{
    public static IServiceCollection AddDialogs(this IServiceCollection services)
    {
        services.AddSingleton<IDialogService, TaskDialogService>();

        return services;
    }
}
