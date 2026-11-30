using System.Text.Json.Serialization;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// A stack frame of an exception, in the form that telemetry sends and the crash report stores.
/// </summary>
/// <param name="Level">The index of the frame in the full stack trace: 0 is the frame that threw the exception.</param>
/// <param name="Method">The full name of the declaring type, a period and the method name.</param>
/// <param name="Assembly">The full name of the assembly that contains the method.</param>
/// <param name="FileName">
/// The path of the source file with the personal names replaced, or <see langword="null"/> when the debug symbols
/// do not provide it.
/// </param>
/// <param name="Line">The line number in the source file, or 0 when it is unknown.</param>
internal sealed record ExceptionFrame(int Level, string Method, string Assembly, string? FileName, int Line)
{
    /// <summary>
    /// The number of characters that the frame counts toward <see cref="ExceptionChain.MaxStackLength"/>.
    /// </summary>
    [JsonIgnore]
    public int Length => Method.Length + Assembly.Length + (FileName?.Length ?? 0);
}
