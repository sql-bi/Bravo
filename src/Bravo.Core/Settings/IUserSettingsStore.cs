using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.Settings;

/// <summary>
/// Provides an abstraction for a store that holds the user settings as a single <see cref="UserSettings"/>
/// value, which is read and saved as a whole.
/// </summary>
public interface IUserSettingsStore
{
    /// <summary>
    /// Occurs after <see cref="SaveAsync"/> has saved new settings, on the thread that completed the save.
    /// </summary>
    /// <remarks>
    /// The event has no data, so a handler reads <see cref="Current"/>. The events of concurrent saves can be
    /// raised in any order, but a handler that reads <see cref="Current"/> always gets the latest settings.
    /// </remarks>
    event EventHandler? Changed;

    /// <summary>
    /// Gets the current settings.
    /// </summary>
    UserSettings Current { get; }

    /// <summary>
    /// Saves the specified settings and then makes them the value of <see cref="Current"/>.
    /// </summary>
    /// <exception cref="BravoException">
    /// The settings couldn't be saved, and <see cref="Current"/> is unchanged. The error code is
    /// <see cref="ErrorCode.SettingsSaveFailed"/>.
    /// </exception>
    Task SaveAsync(UserSettings settings, CancellationToken cancellationToken);
}
