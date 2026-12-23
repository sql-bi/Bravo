using System;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Dialogs;
using Bravo.Host;
using Bravo.Host.WebUI;
using Bravo.Shell;
using Bravo.Tests.Fakes;
using Bravo.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class MainFormFixture : IAsyncLifetime
{
    private readonly WebApplication _host = new BravoHostBuilder(TestHostOptions.Create()).Build();
    private readonly UserDataFolders _userDataFolders = new();

    public Uri Address { get; private set; } = null!;

    public string ApiKey => _host.Services.GetRequiredService<IOptions<BravoHostOptions>>().Value.ApiKey;

    public string CreateUserDataFolder()
    {
        return _userDataFolders.Create();
    }

    /// <summary>
    /// Creates a window that shows the page of the fixture's host and keeps the browser's data in a folder of its own.
    /// </summary>
    internal MainForm CreateWindow(IDialogService? dialogService = null, Action<MainFormOptions>? configure = null)
    {
        var options = new MainFormOptions
        {
            PageAddress = _host.Services.GetRequiredService<IServer>().GetWebUIAddress(ApiKey),
        };
        options.CreationProperties.UserDataFolder = CreateUserDataFolder();
        configure?.Invoke(options);

        return new MainForm(Options.Create(options), dialogService ?? new FakeDialogService());
    }

    public async ValueTask InitializeAsync()
    {
        await _host.StartAsync(TestContext.Current.CancellationToken);
        Address = new Uri(_host.Urls.Single());
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(TestContext.Current.CancellationToken);
        await _host.DisposeAsync();
        await _userDataFolders.DeleteAsync();
    }
}
