using System.ComponentModel;

namespace Bravo.Core.Links;

internal static class LinkErrors
{
    public static Error UntrustedSite { get; } = new("links/untrusted-site", "Bravo does not open links to this site");

    public static Error OpenFailed(Win32Exception exception)
    {
        // .NET adds the address to the message of the exception, and an address can contain the DAX of a measure. Keep
        // only what Windows says, because "Copy Error" copies the exception too.
        var cause = new Win32Exception(exception.NativeErrorCode);

        return new("links/open-failed", "Bravo cannot open the link in your browser", cause);
    }
}
