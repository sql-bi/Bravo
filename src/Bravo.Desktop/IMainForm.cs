namespace Bravo.Desktop;

/// <summary>
/// Defines the operations that the host performs on the main form.
/// </summary>
/// <remarks>
/// A form belongs to the thread that creates it. For this reason, only <c>BravoApplication.Run</c> resolves
/// this interface from the container, and it does so on the STA thread.
/// </remarks>
internal interface IMainForm
{
    /// <summary>
    /// Shows the form and runs its message loop on the calling thread. This method returns after the form closes.
    /// </summary>
    void RunMessageLoop();

    /// <summary>
    /// Requests that the form close. This method is thread-safe and can be called before the form is shown or
    /// after it has closed.
    /// </summary>
    void RequestClose();
}
