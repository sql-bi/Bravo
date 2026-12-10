using Bravo.Host.Hosting;

namespace Bravo.Host;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        var builder = BravoApplication.CreateBuilder(args);

        await using var app = builder.Build();
        await app.RunAsync();
    }
}
