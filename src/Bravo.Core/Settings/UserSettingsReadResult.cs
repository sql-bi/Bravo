using System.Diagnostics.CodeAnalysis;

namespace Bravo.Core.Settings;

/// <summary>
/// The user's settings, and the error that made Bravo use defaults for some or all of them, if any.
/// </summary>
internal sealed record UserSettingsReadResult(UserSettings Settings, UserSettingsException? Error = null)
{
    [MemberNotNullWhen(true, nameof(Error))]
    public bool HasError => Error is not null;
}
