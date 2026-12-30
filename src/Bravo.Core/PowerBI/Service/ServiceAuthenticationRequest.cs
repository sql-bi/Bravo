namespace Bravo.Core.PowerBI.Service;

/// <param name="Cloud">The cloud to sign in to.</param>
/// <param name="Email">The email address of the account.</param>
/// <param name="UseSystemBrowser">
/// Whether to use the system browser instead of the Windows sign-in window.
/// </param>
/// <param name="TokenCache">
/// The token cache of the previous authentication for the same account, or an empty array.
/// </param>
/// <param name="ForceRefresh">
/// Whether to ask Microsoft for a new token even if the previous one hasn't expired, because the service refused it.
/// </param>
internal sealed record ServiceAuthenticationRequest(
    ServiceCloud Cloud,
    string Email,
    bool UseSystemBrowser,
    byte[] TokenCache,
    bool ForceRefresh = false);
