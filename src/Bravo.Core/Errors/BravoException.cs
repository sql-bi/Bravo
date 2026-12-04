using System;

namespace Bravo.Core.Errors;

/// <summary>
/// The exception that is thrown when a use case encounters an error it anticipates, such as an update feed
/// that can't be downloaded.
/// </summary>
/// <remarks>
/// The API responds with status 409 and a problem details object. The <c>code</c> member is <see cref="Code"/>
/// and the <c>detail</c> member is <see cref="Exception.Message"/>, an English sentence. The API also logs the
/// exception, so the code that throws it shouldn't.
/// </remarks>
public sealed class BravoException : Exception
{
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="code"/> is not a member of <see cref="ErrorCode"/>.
    /// </exception>
    public BravoException(ErrorCode code, string message)
        : base(message)
    {
        Code = Validate(code);
    }

    /// <inheritdoc cref="BravoException(ErrorCode, string)"/>
    public BravoException(ErrorCode code, string message, Exception? innerException)
        : base(message, innerException)
    {
        Code = Validate(code);
    }

    public ErrorCode Code { get; }

    private static ErrorCode Validate(ErrorCode code)
    {
        // The API uses the member name as the code in the response, and an undefined value has no name.
        if (!Enum.IsDefined(code))
        {
            throw new ArgumentOutOfRangeException(nameof(code), code, "The value is not a member of ErrorCode.");
        }

        return code;
    }
}
