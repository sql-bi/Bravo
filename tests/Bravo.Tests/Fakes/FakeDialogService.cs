using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Bravo.Dialogs;

namespace Bravo.Tests.Fakes;

/// <summary>
/// Records each error instead of showing it, and returns at once, as if the user had closed it.
/// </summary>
internal sealed class FakeDialogService : IDialogService
{
    public List<Error> Errors { get; } = [];

    public void ShowError(IWin32Window owner, string heading, string text)
    {
        Errors.Add(new Error(owner, heading, text, LinkText: null, LinkAddress: null));
    }

    public void ShowError(IWin32Window owner, string heading, string text, string linkText, Uri linkAddress)
    {
        Errors.Add(new Error(owner, heading, text, linkText, linkAddress));
    }

    public sealed record Error(IWin32Window Owner, string Heading, string Text, string? LinkText, Uri? LinkAddress);
}
