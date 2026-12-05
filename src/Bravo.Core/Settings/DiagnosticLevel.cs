namespace Bravo.Core.Settings;

// The OpenAPI document doesn't include enum member summaries, so the summary below describes each value.
/// <summary>
/// The amount of detail that the web UI's diagnostics pane shows. <c>None</c>: the pane is hidden.
/// <c>Basic</c>: the web UI's main messages, and the warnings and errors in the host log. <c>Verbose</c>: every
/// message, including the host log records below the warning level.
/// </summary>
public enum DiagnosticLevel
{
    // The settings file stores the number, so the numbers must never change.
    None = 0,
    Basic = 1,
    Verbose = 2,
}
