namespace Bravo.Desktop;

/// <summary>
/// Options for the <see cref="MainForm"/>.
/// </summary>
internal sealed class MainFormOptions
{
    /// <summary>
    /// Gets or sets a value that indicates whether the main form title shows the application version.
    /// The default is <see langword="true"/>.
    /// </summary>
    public bool ShowVersion { get; set; } = true;
}
