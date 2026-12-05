using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Settings;

namespace Bravo.Api.Tests;

/// <summary>
/// A user settings store that keeps the settings in memory for a single test. The settings start as the
/// defaults. A test can make saves fail, as they do when the settings file can't be written.
/// </summary>
internal sealed class InMemoryUserSettingsStore : IUserSettingsStore
{
    private volatile UserSettings _current = UserSettings.Default;

    public event EventHandler? Changed;

    public UserSettings Current => _current;

    public bool SaveFails { get; set; }

    public Task SaveAsync(UserSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (SaveFails)
        {
            throw new BravoException(ErrorCode.SettingsSaveFailed, "The settings couldn't be saved.");
        }

        _current = settings;
        Changed?.Invoke(this, EventArgs.Empty);

        return Task.CompletedTask;
    }
}
