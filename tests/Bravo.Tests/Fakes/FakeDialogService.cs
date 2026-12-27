using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Bravo.Core;
using Bravo.Dialogs;

namespace Bravo.Tests.Fakes;

/// <summary>
/// Records each fatal error instead of showing it, and returns as if the user had closed it.
/// </summary>
internal sealed class FakeDialogService : IDialogService
{
    public List<(IWin32Window Owner, FatalError Error)> FatalErrors { get; } = [];

    /// <summary>
    /// What happens while an error is on screen.
    /// </summary>
    public Action? WhileOpen { get; set; }

    public bool Confirm(IWin32Window owner, Confirmation confirmation)
    {
        throw new NotSupportedException("Bravo's window shows only fatal errors.");
    }

    public void ShowError(IWin32Window? owner, Error error)
    {
        throw new NotSupportedException("Bravo's window shows only fatal errors.");
    }

    public void ShowFatalError(IWin32Window owner, FatalError error)
    {
        FatalErrors.Add((owner, error));
        WhileOpen?.Invoke();
    }

    public void ShowWarning(IWin32Window owner, Error error)
    {
        throw new NotSupportedException("Bravo's window shows only fatal errors.");
    }
}
