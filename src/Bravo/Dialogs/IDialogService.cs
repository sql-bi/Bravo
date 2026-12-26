using System.Windows.Forms;
using Bravo.Core;

namespace Bravo.Dialogs;

/// <summary>
/// Shows Bravo's native dialogs. This is an interface because a native dialog doesn't return until a person answers
/// it, which no test can wait for.
/// </summary>
internal interface IDialogService
{
    /// <summary>
    /// Shows an error when there's no window to own the dialog, and waits until the user closes it.
    /// </summary>
    void ShowError(Error error);

    /// <summary>
    /// Shows an error that closes Bravo, and waits until the user has read it. Closing Bravo is up to the caller.
    /// </summary>
    void ShowFatalError(IWin32Window owner, FatalError error);
}
