using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Network;

/// <summary>
/// Prompts the user for the proxy credentials.
/// </summary>
public interface IProxyCredentialPrompt
{
    /// <summary>
    /// Shows the prompt and completes when the user closes it. A call that is made while the prompt is shown
    /// doesn't show a second prompt, and it completes with the same result.
    /// </summary>
    /// <param name="userName">
    /// The user name that the prompt shows at first, in the format of <see cref="CredentialUserName"/>, or
    /// <see langword="null"/> to show none.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that cancels the call before the prompt is shown. After that, only the user closes the prompt,
    /// so that what the user enters isn't lost.
    /// </param>
    /// <returns>
    /// The credentials that the user entered, or <see langword="null"/> if the user canceled the prompt or the
    /// application has no window to show it in.
    /// </returns>
    Task<NetworkCredential?> PromptForCredentialsAsync(string? userName, CancellationToken cancellationToken);
}
