using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.Network;

/// <summary>
/// Gets the proxy credentials from the user and stores them.
/// </summary>
public sealed class ProxyCredentialProvider(IProxyCredentialPrompt prompt, IProxyCredentialStore store)
{
    private readonly IProxyCredentialPrompt _prompt = prompt;
    private readonly IProxyCredentialStore _store = store;

    /// <summary>
    /// Prompts the user for the proxy credentials and stores the ones that the user enters. The application
    /// uses them the next time a proxy server requests authentication.
    /// </summary>
    /// <param name="cancellationToken">
    /// A token that cancels the call before the prompt is shown. Credentials that the user enters after that
    /// are stored even if the token is canceled meanwhile.
    /// </param>
    /// <returns>
    /// The credentials that the user entered, or <see langword="null"/> if the user entered none. In that case,
    /// the stored credentials, if any, are unchanged.
    /// </returns>
    /// <exception cref="BravoException">
    /// The credentials couldn't be stored. The error code is
    /// <see cref="ErrorCode.ProxyCredentialsStoreFailed"/>.
    /// </exception>
    public async Task<NetworkCredential?> GetAsync(CancellationToken cancellationToken)
    {
        // Show the stored user name in the prompt, so that the user sees which account is stored.
        var stored = _store.GetCredential();
        var userName = stored is null ? null : CredentialUserName.FromCredential(stored);

        var entered = await _prompt.PromptForCredentialsAsync(userName, cancellationToken).ConfigureAwait(false);
        if (entered is not null)
        {
            _store.AddOrUpdate(entered);
        }

        return entered;
    }
}
