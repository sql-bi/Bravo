namespace Bravo.Platform.Windows.Network;

/// <summary>
/// Options for the <see cref="WindowsProxyCredentialStore"/>.
/// </summary>
public sealed class WindowsProxyCredentialStoreOptions
{
    /// <summary>
    /// The target name that a development build uses, so that it never reads or replaces the credentials of
    /// the installed application.
    /// </summary>
    public const string DevelopmentTargetName = "Bravo for Power BI (development)/proxy";

    // Users have stored credentials under this name, so it must never change.
    /// <summary>
    /// Gets or sets the target name of the credential in Windows Credential Manager. Defaults to the name that
    /// the installed application uses.
    /// </summary>
    public string TargetName { get; set; } = "Bravo for Power BI/proxy";
}
