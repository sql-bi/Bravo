using System;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Host;
using Bravo.Shell;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class MainFormFixture : IAsyncLifetime
{
    private readonly WebApplication _host = BravoHost.Create();
    private readonly UserDataFolders _userDataFolders = new();

    public Uri Address { get; private set; } = null!;

    public string ApiKey => Services.GetRequiredService<IOptions<BravoHostOptions>>().Value.ApiKey;

    public IServiceProvider Services => _host.Services;

    public string CreateUserDataFolder()
    {
        return _userDataFolders.Create();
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
