using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Settings;

/// <summary>
/// Holds the user settings as a single immutable <see cref="UserSettings"/> value, which is read and replaced
/// as a whole.
/// </summary>
public interface IUserSettingsStore
{
    /// <summary>
    /// Raised after <see cref="ReplaceAsync"/> has replaced the settings, on the thread that completed the
    /// replacement.
    /// </summary>
    /// <remarks>
    /// The event carries no data: a handler must read <see cref="Current"/> when it runs. The events of
    /// concurrent replacements can arrive in any order, and a handler that reads <see cref="Current"/> still ends
    /// up with the latest settings.
    /// </remarks>
    event EventHandler? Changed;

    UserSettings Current { get; }

    /// <summary>
    /// Saves the settings, then makes them the value of <see cref="Current"/>.
    /// </summary>
    /// <exception cref="Errors.BravoException">
    /// <see cref="Errors.ErrorCode.SettingsSaveFailed"/>: the settings could not be saved, and
    /// <see cref="Current"/> is unchanged.
    /// </exception>
    Task ReplaceAsync(UserSettings settings, CancellationToken cancellationToken);
}
