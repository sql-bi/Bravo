using System;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Bravo.Api.Security;

/// <summary>
/// The bearer token that every request to the API must carry.
/// </summary>
/// <remarks>
/// Each process creates its own token from 32 random bytes and holds it in memory only. A client sends it only in
/// the <c>Authorization</c> header, never in a URL or a cookie. No code may log it. Only a development build
/// started with <c>--dev-connection-file</c> writes it to a file.
/// </remarks>
public sealed class ApiToken
{
    private const int RandomByteCount = 32;

    private readonly byte[] _valueBytes;

    public ApiToken()
    {
        Value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RandomByteCount));
        _valueBytes = Encoding.ASCII.GetBytes(Value);
    }

    /// <summary>
    /// The token as a client sends it in the <c>Authorization</c> header: the base64url encoding of the random
    /// bytes, without padding.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Returns whether <paramref name="candidate"/> is the token.
    /// </summary>
    /// <remarks>
    /// The comparison takes the same time for any candidate of the right length, so its duration does not reveal
    /// how many characters match.
    /// </remarks>
    public bool Matches(ReadOnlySpan<char> candidate)
    {
        // This early return reveals only the length of the token, which is not secret.
        if (candidate.Length != _valueBytes.Length)
        {
            return false;
        }

        Span<byte> candidateBytes = stackalloc byte[_valueBytes.Length];
        Encoding.ASCII.GetBytes(candidate, candidateBytes);

        return CryptographicOperations.FixedTimeEquals(candidateBytes, _valueBytes);
    }
}
