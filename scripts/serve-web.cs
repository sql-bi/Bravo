#:project ../src/Bravo.Host

// File-based apps turn on Native AOT by default, which turns off the reflection-based JSON that the host uses.
#:property PublishAot=false

using System;
using System.IO;
using System.Threading.Tasks;
using Bravo.Host.Hosting;
using Microsoft.Extensions.Hosting;

namespace Bravo.Scripts;

internal static class Program
{
    // .claude/launch.json opens the web UI on the same port.
    private const int Port = 5180;

    private static async Task Main()
    {
        var scripts = AppContext.GetData("EntryPointFileDirectoryPath") as string
            ?? throw new InvalidOperationException("Run this file with dotnet run.");
        var web = Path.GetFullPath(Path.Combine(scripts, "..", "web"));

        var builder = BravoApplication.CreateBuilder(new BravoApplicationOptions
        {
            EnvironmentName = Environments.Development,
            Port = Port,
            WebRootPaths = [Path.Combine(web, "wwwroot"), Path.Combine(web, "dist")],
        });

        await using var app = builder.Build();
        await app.StartAsync();

        Console.WriteLine($"Bravo is running at {app.Address}#token={app.ApiToken}");

        await app.WaitForShutdownAsync();
    }
}
