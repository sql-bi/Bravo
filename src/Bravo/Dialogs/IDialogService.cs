using System.Windows.Forms;
using Bravo.Core;

namespace Bravo.Dialogs;

/// <summary>
/// Shows Bravo's native dialogs, and waits until the user closes them. If the owner has a dialog open, the new one
/// appears over it. This is an interface because a native dialog waits for a person to close it, so tests need a fake.
/// </summary>
internal interface IDialogService
{
    /// <summary>
    /// Asks the user to confirm an action. Returns <see langword="false"/> if the user cancels.
    /// </summary>
    bool Confirm(IWin32Window owner, Confirmation confirmation);

    /// <summary>
    /// Shows an error. The owner is <see langword="null"/> only when Bravo has no window yet.
    /// </summary>
    void ShowError(IWin32Window? owner, Error error);

    /// <summary>
    /// Shows an error that ends Bravo. The caller is responsible for closing Bravo.
    /// </summary>
    void ShowFatalError(IWin32Window owner, FatalError error);

    /// <summary>
    /// Shows an error that the user can solve by making another choice, such as a different file name.
    /// </summary>
    void ShowWarning(IWin32Window owner, Error error);
}
