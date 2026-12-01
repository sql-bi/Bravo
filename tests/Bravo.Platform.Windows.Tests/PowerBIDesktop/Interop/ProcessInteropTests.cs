using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Bravo.Platform.Windows.PowerBIDesktop.Interop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop.Interop;

public sealed class ProcessInteropTests
{
    [Fact]
    public void GetProcesses_ThisProcess_IsListedWithTheFileNameOfItsExecutable()
    {
        var processes = ProcessInterop.GetProcesses();

        var entry = Assert.Single(processes, process => process.ProcessId == Environment.ProcessId);
        Assert.Equal(Path.GetFileName(Environment.ProcessPath), entry.ImageName, ignoreCase: true);
    }

    [Fact]
    public void GetProcesses_ProcessThatThisProcessStarted_HasThisProcessAsItsParent()
    {
        using var child = StartChildThatWaits();
        try
        {
            var processes = ProcessInterop.GetProcesses();

            var entry = Assert.Single(processes, process => process.ProcessId == child.Id);
            Assert.Equal(Environment.ProcessId, entry.ParentProcessId);
            Assert.Equal("cmd.exe", entry.ImageName, ignoreCase: true);
        }
        finally
        {
            child.Kill();
            child.WaitForExit();
        }
    }

    [Fact]
    public void GetProcesses_AnyComputer_ListsEachProcessOnce()
    {
        var processes = ProcessInterop.GetProcesses();

        Assert.Equal(processes.Count, processes.Select(process => process.ProcessId).Distinct().Count());
    }

    [Fact]
    public void GetSessionId_ThisProcess_ReturnsItsSession()
    {
        using var current = Process.GetCurrentProcess();

        var sessionId = ProcessInterop.GetSessionId(Environment.ProcessId);

        Assert.Equal(current.SessionId, sessionId);
    }

    // No process has the ID 3: the IDs that Windows gives are multiples of 4.
    [Fact]
    public void GetSessionId_ProcessThatDoesNotExist_ReturnsNull()
    {
        var sessionId = ProcessInterop.GetSessionId(processId: 3);

        Assert.Null(sessionId);
    }

    // The command interpreter with "pause" waits for a key on its standard input, which is a pipe that the test
    // never writes to: the process stays until the test ends it. It shows no window.
    private static Process StartChildThatWaits()
    {
        var interpreter = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var start = new ProcessStartInfo(interpreter, "/d /c pause")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };

        return Process.Start(start) ?? throw new InvalidOperationException("The child process did not start.");
    }
}
