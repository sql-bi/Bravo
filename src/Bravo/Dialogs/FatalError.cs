namespace Bravo.Dialogs;

/// <summary>
/// An error that Bravo can't recover from.
/// </summary>
internal sealed record FatalError(string Heading, string Text)
{
    public DialogLink? Link { get; init; }
}
