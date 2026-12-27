namespace Bravo.Dialogs;

/// <param name="Heading">The problem, in a few words.</param>
/// <param name="Text">What happened, and what the user can do.</param>
/// <param name="Cause">The technical cause, which only the details of the dialog show.</param>
internal sealed record FatalError(string Heading, string Text, string Cause)
{
    public DialogLink? Link { get; init; }
}
