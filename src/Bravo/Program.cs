using System;

namespace Bravo;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var app = BravoApplication.Create();
        app.Run();
    }
}
