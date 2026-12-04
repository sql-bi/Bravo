using System.Threading;
using System.Threading.Tasks;
using Bravo.Platform.Windows.PowerBI.Service.Entra;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service.Entra;

/// <summary>
/// Returns the window handle that the test supplies, or <see langword="null"/> for an application without a
/// window.
/// </summary>
internal sealed class FakeParentWindowProvider(nint? handle) : IParentWindowProvider
{
    private readonly nint? _handle = handle;

    public Task<nint?> GetWindowHandleAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(_handle);
    }
}
