using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Events;
using Bravo.Platform.Windows.Settings;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Settings;

/// <summary>
/// Forces the settings file to be read at host startup.
/// </summary>
/// <remarks>
/// If the file could not be read, publishes the <c>SettingsReadFailed</c> host event, so that the web UI tells the
/// user why the settings are back to their defaults.
/// </remarks>
internal sealed class SettingsReadFailureNotice(FileUserSettingsStore store, IHostEventPublisher events) : IHostedService
{
    private readonly FileUserSettingsStore _store = store;
    private readonly IHostEventPublisher _events = events;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_store.ReadFailed)
        {
            _events.PublishSettingsReadFailed();
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
