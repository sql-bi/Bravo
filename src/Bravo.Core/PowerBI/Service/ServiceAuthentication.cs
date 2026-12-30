namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents a successful authentication.
/// </summary>
/// <param name="Token">
/// The token. Its email address can differ from the requested one, because the user can choose another account in the
/// sign-in window.
/// </param>
/// <param name="Name">The user's display name.</param>
/// <param name="TokenCache">The token cache to pass to the next request for the same account.</param>
internal sealed record ServiceAuthentication(ServiceToken Token, string Name, byte[] TokenCache);
