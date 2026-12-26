using Bravo.Core.Files;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Dialogs;

internal static class DialogsServiceCollectionExtensions
{
    public static IServiceCollection AddDialogs(this IServiceCollection services)
    {
        services.AddSingleton<IDialogService, TaskDialogService>();
        services.AddSingleton<IFilePicker, FilePicker>();

        return services;
    }
}
