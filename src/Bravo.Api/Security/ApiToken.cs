using System;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Bravo.Api.Security;

/// <summary>
/// Represents the bearer token that every request to the API must include.
/// </summary>
/// <remarks>
/// Each process generates its own token and keeps it only in memory. Clients send the token in the
/// <c>Authorization</c> header, never in a URL or a cookie, and the token is never logged.
/// </remarks>
public sealed class ApiToken
{
    private const int ByteCount = 32;

    private readonly byte[] _valueBytes;

    public ApiToken()
    {
        Value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteCount));
        _valueBytes = Encoding.ASCII.GetBytes(Value);
    }

    /// <summary>
    /// Gets the token in the form that clients send, which is 32 random bytes encoded as base64url without
    /// padding.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Determines whether the specified candidate matches the token. The comparison takes the same amount of
    /// time for any candidate of the correct length.
    /// </summary>
    public bool Matches(ReadOnlySpan<char> candidate)
    {
        // The token length isn't secret, so it's safe to return early.
        if (candidate.Length != _valueBytes.Length)
        {
            return false;
        }

        Span<byte> candidateBytes = stackalloc byte[_valueBytes.Length];
        Encoding.ASCII.GetBytes(candidate, candidateBytes);

        return CryptographicOperations.FixedTimeEquals(candidateBytes, _valueBytes);
    }
}
