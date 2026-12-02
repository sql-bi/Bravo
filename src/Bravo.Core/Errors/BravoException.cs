using System;

namespace Bravo.Core.Errors;

/// <summary>
/// An error that a use case expects, such as an update feed that cannot be downloaded.
/// </summary>
/// <remarks>
/// The API responds to it with status 409 and a problem details object. <see cref="Code"/> is its <c>code</c>
/// member, by which the web UI selects the text that it shows. <see cref="Exception.Message"/>, a sentence in
/// English, is its <c>detail</c> member. The API also logs the exception, so the code that throws it does not.
/// </remarks>
public sealed class BravoException : Exception
{
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="code"/> is not a member of <see cref="ErrorCode"/>.
    /// </exception>
    public BravoException(ErrorCode code, string message)
        : base(message)
    {
        Code = RequireListed(code);
    }

    /// <inheritdoc cref="BravoException(ErrorCode, string)"/>
    public BravoException(ErrorCode code, string message, Exception? innerException)
        : base(message, innerException)
    {
        Code = RequireListed(code);
    }

    public ErrorCode Code { get; }

    /// <summary>
    /// Rejects a number that was cast to <see cref="ErrorCode"/> and is not one of its members.
    /// </summary>
    private static ErrorCode RequireListed(ErrorCode code)
    {
        // The API writes the member name as the code of the response.
        if (!Enum.IsDefined(code))
        {
            throw new ArgumentOutOfRangeException(nameof(code), code, "The code is not a member of the list.");
        }

        return code;
    }
}
