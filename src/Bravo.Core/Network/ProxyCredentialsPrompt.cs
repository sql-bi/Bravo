using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Network;

/// <summary>
/// Prompts the user for proxy credentials and stores them.
/// </summary>
/// <remarks>
/// They are used from the next authentication challenge of a proxy.
/// </remarks>
public sealed class ProxyCredentialsPrompt(IProxyCredentialDialog dialog, IProxyCredentialStore store)
{
    private readonly IProxyCredentialDialog _dialog = dialog;
    private readonly IProxyCredentialStore _store = store;

    /// <returns>
    /// <see langword="true"/> if the user entered credentials. Otherwise the stored credentials, if any, are
    /// left unchanged.
    /// </returns>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        // Pre-fill the dialog with the stored user name, so that the user sees which account is stored.
        var kept = _store.Read();
        var userName = kept is null ? null : CredentialUserName.FromCredential(kept);

        var entered = await _dialog.ShowAsync(userName, cancellationToken).ConfigureAwait(false);
        if (entered is null)
        {
            return false;
        }

        _store.Write(entered);

        return true;
    }
}
