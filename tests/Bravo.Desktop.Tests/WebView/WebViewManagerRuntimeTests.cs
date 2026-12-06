using System;
using Bravo.Desktop.WebView;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// Tests how the manager treats an API that the installed WebView2 Runtime is too old for. The exceptions are
/// the ones that the WebView2 SDK throws in that case, so no test needs an old runtime.
/// </summary>
public sealed class WebViewManagerRuntimeTests
{
    [Fact]
    public void InvokeIfSupported_RuntimeSupportsTheApi_InvokesTheAction()
    {
        var isInvoked = false;

        WebViewManager.InvokeIfSupported(() => isInvoked = true);

        Assert.True(isInvoked);
    }

    [Fact]
    public void InvokeIfSupported_RuntimeLacksTheInterface_IgnoresTheFailure()
    {
        WebViewManager.InvokeIfSupported(() => throw new InvalidCastException("No such interface supported"));
    }

    [Fact]
    public void InvokeIfSupported_RuntimeLacksTheInterfaceOfAMember_IgnoresTheFailure()
    {
        WebViewManager.InvokeIfSupported(
            () => throw new NotImplementedException("Unable to cast to the interface.", new InvalidCastException()));
    }

    [Fact]
    public void InvokeIfSupported_AnyOtherFailure_ThrowsIt()
    {
        Assert.Throws<NotImplementedException>(() => WebViewManager.InvokeIfSupported(() => throw new NotImplementedException()));
        Assert.Throws<InvalidOperationException>(() => WebViewManager.InvokeIfSupported(() => throw new InvalidOperationException()));
    }
}
