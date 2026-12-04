using System.Threading;
using System.Threading.Tasks;
using Bravo.Desktop.Shell;
using Bravo.Platform.Windows.PowerBI.Service.Entra;

namespace Bravo.Desktop.PowerBI;

/// <summary>
/// Provides the main window as the owner of the sign-in window, so that the sign-in window opens in front of the
/// application instead of behind it.
/// </summary>
internal sealed class MainWindowHandleProvider(MainWindowDispatcher dispatcher) : IParentWindowProvider
{
    private readonly MainWindowDispatcher _dispatcher = dispatcher;

    public Task<nint?> GetWindowHandleAsync(CancellationToken cancellationToken)
    {
        return _dispatcher.GetWindowHandleAsync(cancellationToken);
    }
}
