using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Network;

public interface IProxyCredentialDialog
{
    /// <summary>
    /// Shows the dialog and completes when the user closes it.
    /// </summary>
    /// <remarks>
    /// The dialog is pre-filled with <paramref name="userName"/>, in the format of
    /// <see cref="CredentialUserName"/>, or has an empty user name when it is <see langword="null"/>.
    /// </remarks>
    /// <returns>
    /// The credentials that the user entered, or <see langword="null"/> if the user entered none: the user
    /// cancelled the dialog, or the application has no window to show it in.
    /// </returns>
    Task<NetworkCredential?> ShowAsync(string? userName, CancellationToken cancellationToken);
}
