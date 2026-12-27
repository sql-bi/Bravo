using System;
using Bravo.Core.Startup;
using Bravo.Dialogs;
using Bravo.Platform.Windows.SingleInstance;

namespace Bravo;

internal sealed class BravoInstance(IDialogService dialogService) : ApplicationInstance(ApplicationId)
{
    // Never change this ID. Every version of Bravo uses it to find the one that's already open.
    private const string ApplicationId = "Bravo.8D4D9F1D39F94C7789D84729480D8198";

    private readonly IDialogService _dialogService = dialogService;

    /// <summary>
    /// Makes this the running Bravo. If another one is already open, sends it the arguments instead and returns
    /// <see langword="false"/>. If the other one can't be reached, also shows an error.
    /// </summary>
    public bool TryStart(CommandLineArguments arguments, TimeSpan timeout)
    {
        // Blocking is safe here, because no control has installed the Windows Forms synchronization context yet.
        var result = RegisterOrRedirectAsync(arguments.Args, timeout).GetAwaiter().GetResult();
        if (!result.IsSuccess)
        {
            _dialogService.ShowError(owner: null, result.Error);
        }

        return IsCurrent;
    }
}
