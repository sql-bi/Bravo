using Bravo.Platform.Windows.PowerBIDesktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

public sealed class PowerBIDesktopInstanceTests
{
    // What the computer of the test has open is not known: none on a GitHub Actions runner, any number on the
    // computer of a developer. The test proves that the real processes, the real TCP table and the real windows
    // are read without an error.
    [Fact]
    public void GetInstances_WhateverIsRunning_ReturnsWithoutAnError()
    {
        var instances = PowerBIDesktopInstance.GetInstances();

        Assert.All(instances, instance => Assert.True(instance.ProcessId > 0));
    }
}
