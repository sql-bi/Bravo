using System;
using Microsoft.AspNetCore.Builder;

namespace Bravo.Host;

internal static class BravoHost
{
    public static WebApplication Create() => Create(new BravoHostOptions());

    public static WebApplication Create(BravoHostOptions options) => CreateBuilder(options).Build();

    public static BravoHostBuilder CreateBuilder() => CreateBuilder(new BravoHostOptions());

    public static BravoHostBuilder CreateBuilder(BravoHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new BravoHostBuilder(options);
    }
}
