using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Reads the signed-in account's picture from the Power BI service.
/// </summary>
public interface IAccountPictureSource
{
    /// <summary>
    /// Returns the picture bytes as the service sends them, or <see langword="null"/> if the account has no
    /// picture.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInRequired"/>: the session's access token can't be refreshed without user
    /// interaction.
    /// A <see cref="Network.NetworkFailure"/> error code: the request didn't reach the service.
    /// </exception>
    Task<byte[]?> GetPictureAsync(ServiceSession session, CancellationToken cancellationToken);
}
