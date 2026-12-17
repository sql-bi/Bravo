using System;
using System.Windows.Forms;

namespace Bravo.Dialogs;

/// <summary>
/// Shows Bravo's native dialogs. A native dialog waits for someone to close it, so this is an interface: tests
/// replace it with one that returns at once.
/// </summary>
internal interface IDialogService
{
    /// <summary>
    /// Shows an error and waits until the user closes it.
    /// </summary>
    void ShowError(IWin32Window owner, string heading, string text);

    /// <summary>
    /// Shows an error with a link and waits until the user closes it. Opens the link if the user clicks it.
    /// </summary>
    void ShowError(IWin32Window owner, string heading, string text, string linkText, Uri linkAddress);
}
