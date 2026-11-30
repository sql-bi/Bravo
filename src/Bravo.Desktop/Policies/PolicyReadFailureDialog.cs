using System;
using System.Windows.Forms;
using Bravo.Platform.Windows.Policies;

namespace Bravo.Desktop.Policies;

internal static class PolicyReadFailureDialog
{
    /// <summary>
    /// Shows an error message box: the application cannot start because its policies cannot be read. The
    /// message names the registry key. Returns the exit code for the process,
    /// <see cref="ExitCode.PoliciesUnreadable"/>.
    /// </summary>
    public static int End(PolicyReadException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        _ = MessageBox.Show(CreateText(exception.KeyName), Product.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
        return ExitCode.PoliciesUnreadable;
    }

    internal static string CreateText(string keyName)
    {
        var separator = Environment.NewLine + Environment.NewLine;
        return $"{Product.Name} cannot start: the policies that your organization set for it cannot be read."
            + $"{separator}Ask your administrator to check the permissions of the registry key {keyName}.";
    }
}
