using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Provides the signed-in account's picture in the form that the web UI displays.
/// </summary>
public sealed class AccountPicture(ServiceSessionStore sessions, IAccountPictureSource source)
{
    // Far larger than any account picture. The limit exists because the web UI keeps the data URL in its storage.
    private const int MaxLength = 1024 * 1024;

    private readonly ServiceSessionStore _sessions = sessions;
    private readonly IAccountPictureSource _source = source;

    /// <summary>
    /// Returns the signed-in account's picture as a <c>data:</c> URL, or <see langword="null"/> if the account
    /// has no picture or the service returns something that isn't an image.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInRequired"/>: no account is signed in, or its access token can't be refreshed
    /// without user interaction.
    /// A <see cref="Network.NetworkFailure"/> error code: the request didn't reach the service.
    /// </exception>
    public async Task<string?> GetDataUrlAsync(CancellationToken cancellationToken)
    {
        var session = _sessions.GetRequiredSession();
        var picture = await _source.GetPictureAsync(session, cancellationToken).ConfigureAwait(false);

        return picture is null ? null : ToDataUrl(picture);
    }

    private static string? ToDataUrl(ReadOnlySpan<byte> picture)
    {
        // The web UI sets the URL on an image element. The media type comes from the bytes themselves, never
        // from a response header, and only the four raster formats below are accepted.
        if (picture.Length > MaxLength || GetMediaType(picture) is not { } mediaType)
        {
            return null;
        }

        return $"data:{mediaType};base64,{Convert.ToBase64String(picture)}";
    }

    private static string? GetMediaType(ReadOnlySpan<byte> picture)
    {
        if (picture.StartsWith<byte>([0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (picture.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (picture.StartsWith("GIF87a"u8) || picture.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }

        return picture.StartsWith("BM"u8) ? "image/bmp" : null;
    }
}
