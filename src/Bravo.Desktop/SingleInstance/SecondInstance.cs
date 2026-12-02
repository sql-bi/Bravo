using System.Windows.Forms;
using Bravo.Platform.Windows.SingleInstance;

namespace Bravo.Desktop.SingleInstance;

internal static class SecondInstance
{
    /// <summary>
    /// Returns the exit code of a process that is not the single-instance owner.
    /// </summary>
    /// <remarks>
    /// When the owner accepted its request, it shows nothing and returns <see cref="ExitCode.Success"/>. Otherwise
    /// it shows a warning message box and returns <see cref="ExitCode.ActivationNotDelivered"/>.
    /// </remarks>
    public static int End(ArbitrationResult arbitration)
    {
        if (arbitration.Failure is not { } failure)
        {
            return ExitCode.Success;
        }

        var text = HandOverFailureMessage.For(failure);
        _ = MessageBox.Show(text, Product.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return ExitCode.ActivationNotDelivered;
    }
}
