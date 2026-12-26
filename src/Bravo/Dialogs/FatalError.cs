namespace Bravo.Dialogs;

internal sealed record FatalError(string Heading, string Text)
{
    public DialogLink? Link { get; init; }
}
