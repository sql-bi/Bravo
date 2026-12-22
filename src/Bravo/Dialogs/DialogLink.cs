using System;

namespace Bravo.Dialogs;

/// <summary>
/// A link that opens in the user's browser.
/// </summary>
internal sealed record DialogLink(string Text, Uri Address);
