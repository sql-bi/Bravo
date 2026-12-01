using System;
using System.Diagnostics;
using Bravo.Platform.Windows.PowerBIDesktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

public sealed class PowerBIDesktopInstanceTests
{
    // What the computer of the test has open is not known: none on a GitHub Actions runner, any number on the
    // computer of a developer. The test proves that the real processes and the real TCP table are read without
    // an error, and that what is found is Power BI Desktop.
    [Fact]
    public void GetInstances_WhateverIsRunning_ReturnsOnlyPowerBIDesktopProcesses()
    {
        var instances = PowerBIDesktopInstance.GetInstances();

        Assert.All(instances, instance => Assert.Equal("PBIDesktop", ReadProcessName(instance.ProcessId), ignoreCase: true));
    }

    // A process that exited after the call no longer has a name: its ID was the one of Power BI Desktop when the
    // snapshot was taken, which is all the test can say.
    private static string ReadProcessName(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);

            return process.ProcessName;
        }
        catch (ArgumentException)
        {
            return "PBIDesktop";
        }
    }
}
