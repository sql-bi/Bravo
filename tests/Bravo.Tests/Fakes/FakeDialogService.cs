using System.Collections.Generic;
using System.Windows.Forms;
using Bravo.Dialogs;

namespace Bravo.Tests.Fakes;

/// <summary>
/// Records each error instead of showing it, and returns at once, as if the user had closed it.
/// </summary>
internal sealed class FakeDialogService : IDialogService
{
    public List<(IWin32Window Owner, FatalError Error)> FatalErrors { get; } = [];

    public void ShowFatalError(IWin32Window owner, FatalError error)
    {
        FatalErrors.Add((owner, error));
    }
}
