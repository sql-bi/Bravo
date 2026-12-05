namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Contains details for a stack frame, with personal data redacted.
/// </summary>
/// <param name="Level">The frame index in the stack trace. Frame 0 is where the exception was thrown.</param>
/// <param name="Method">The full name of the declaring type, a period, and the method name.</param>
/// <param name="Assembly">The full name of the assembly that contains the method.</param>
/// <param name="FileName">
/// The source file path, or <see langword="null"/> if the debug symbols don't provide it.
/// </param>
/// <param name="Line">The line number in the source file, or 0 if it's unknown.</param>
internal sealed record StackFrameInfo(int Level, string Method, string Assembly, string? FileName, int Line)
{
    /// <summary>
    /// Gets the number of characters that the frame counts toward
    /// <see cref="ExceptionDetailsProvider.MaxStackLength"/>.
    /// </summary>
    public int Length => Method.Length + Assembly.Length + (FileName?.Length ?? 0);
}
