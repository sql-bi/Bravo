using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

/// <summary>
/// Provides the application window that owns a sign-in window.
/// </summary>
public interface IParentWindowProvider
{
    /// <summary>
    /// Returns the window handle, or <see langword="null"/> if the application currently has no window, for
    /// example while it starts or closes.
    /// </summary>
    Task<nint?> GetWindowHandleAsync(CancellationToken cancellationToken);
}
