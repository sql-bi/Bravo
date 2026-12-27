namespace Bravo.Dialogs;

/// <summary>
/// Represents a question about whether to go ahead with an action. The buttons are the action and Cancel.
/// </summary>
internal sealed record Confirmation(string Heading, string Text, string Action);
