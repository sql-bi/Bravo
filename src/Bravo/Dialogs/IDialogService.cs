using System.Windows.Forms;
using Bravo.Core;

namespace Bravo.Dialogs;

/// <summary>
/// Shows Bravo's native dialogs. This is an interface because a native dialog waits for a person to close it, so tests
/// need a fake.
/// </summary>
internal interface IDialogService
{
    /// <summary>
    /// Shows an error when there's no window to own the dialog, and waits until the user closes it.
    /// </summary>
    void ShowError(Error error);

    /// <summary>
    /// Shows an error that ends Bravo, and waits until the user closes the dialog. The caller is responsible for
    /// closing Bravo.
    /// </summary>
    void ShowFatalError(IWin32Window owner, FatalError error);
}
