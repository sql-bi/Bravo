using System.ComponentModel;
using System.Runtime.InteropServices;
using Bravo.Core.Links;
using Xunit;

namespace Bravo.Core.Tests.Links;

public sealed class LinkErrorsTests
{
    [Fact]
    public void OpenFailed_LeavesOutAddress()
    {
        const int AccessDenied = 5;
        var exception = new Win32Exception(AccessDenied, "An error occurred trying to start process 'https://...'.");

        var error = LinkErrors.OpenFailed(exception);

        Assert.Equal("links/open-failed", error.Code);
        Assert.Equal(Marshal.GetPInvokeErrorMessage(AccessDenied), error.Detail);
        // "Copy Error" copies the exception too.
        Assert.DoesNotContain("https://", error.Exception?.ToString());
    }
}
