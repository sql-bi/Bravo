using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Tests.Shared;

/// <summary>
/// Every version of Bravo depends on the pipe's name, so this class builds the name itself instead of asking the code
/// under test.
/// </summary>
internal sealed class SingleInstancePipe(string applicationId)
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    public string Name { get; } = GetName(applicationId);

    public bool Exists => Directory.GetFiles(@"\\.\pipe\").Contains($@"\\.\pipe\{Name}");

    public async Task<NamedPipeClientStream> ConnectAsync()
    {
        var client = new NamedPipeClientStream(
            ".",
            Name,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(s_timeout, TestContext.Current.CancellationToken);

        return client;
    }

    private static string GetName(string applicationId)
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();

        return $"{applicationId}.{process.SessionId}.{identity.User}";
    }
}
