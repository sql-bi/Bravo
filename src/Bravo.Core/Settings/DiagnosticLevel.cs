namespace Bravo.Core.Settings;

// The OpenAPI document has the summary of an enum type but not the summaries of its members, so the summary of the
// type describes each value.
/// <summary>
/// How much the diagnostics pane of the web UI shows. <c>None</c>: the pane is hidden. <c>Basic</c>: the main
/// messages of the web UI, and the warnings and errors of the host log. <c>Verbose</c>: every message, including
/// the host log records below the warning level.
/// </summary>
public enum DiagnosticLevel
{
    None,

    Basic,

    Verbose,
}
