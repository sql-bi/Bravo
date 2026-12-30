using System;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents the account that the user last signed in with. Bravo remembers all of it, encrypted, in
/// <see cref="ServiceAccountFile"/>.
/// </summary>
internal sealed record ServiceAccount
{
    public required string Email { get; init; }

    public required string Name { get; init; }

    /// <summary>
    /// Gets the cloud that the user chose.
    /// </summary>
    public required ServiceCloud Cloud { get; init; }

    /// <summary>
    /// Gets the clouds that the user can choose from.
    /// </summary>
    public required ServiceCloud[] Clouds { get; init; }

    public ServicePhoto? Photo { get; init; }

    /// <summary>
    /// Gets a value indicating whether the user signed in with the system browser. A token can only be renewed in the
    /// way it was obtained.
    /// </summary>
    public required bool UseSystemBrowser { get; init; }

    /// <summary>
    /// Gets the token cache of the sign-in library. It holds tokens only if the user signed in with the system browser.
    /// Otherwise, Windows keeps them. Never let it leave Bravo.Core.
    /// </summary>
    public required byte[] TokenCache { get; init; }

    public bool HasEmail(string email)
    {
        return string.Equals(Email, email, StringComparison.OrdinalIgnoreCase);
    }
}
