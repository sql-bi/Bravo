using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Network;

public interface IProxyCredentialDialog
{
    /// <summary>
    /// Shows the dialog, and returns when the user has closed it. The dialog opens with
    /// <paramref name="userName"/> in it, a user name as <see cref="CredentialUserName"/> writes it, or with
    /// none when it is <see langword="null"/>.
    /// </summary>
    /// <returns>
    /// What the user entered, or <see langword="null"/> when the user entered nothing: the dialog was
    /// cancelled, or the application has no window to show it in.
    /// </returns>
    Task<NetworkCredential?> ShowAsync(string? userName, CancellationToken cancellationToken);
}
