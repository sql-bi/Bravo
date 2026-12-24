using System;

namespace Bravo;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        using var app = BravoApplication.Create(args);
        app.Run();
    }
}
