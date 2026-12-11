using System;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Bravo.Host.Hosting;
using Xunit;

namespace Bravo.Host.Tests.Hosting;

public sealed class BravoApplicationBuilderTests
{
    [Fact]
    public async Task EnvironmentVariables_DoNotConfigureTheApplication()
    {
        string[] variables = ["ASPNETCORE_ENVIRONMENT", "DOTNET_ENVIRONMENT"];
        var previousValues = Array.ConvertAll(variables, Environment.GetEnvironmentVariable);

        try
        {
            foreach (var variable in variables)
            {
                Environment.SetEnvironmentVariable(variable, "Development");
            }

            await using var app = await BravoApplicationFixture.StartApplicationAsync();
            using var client = BravoApplicationFixture.CreateClient(app, withToken: true);

            var application = await client.GetFromJsonAsync<ApplicationInfo>(
                BravoApplicationFixture.AnyApiRoute, TestContext.Current.CancellationToken);

            Assert.False(application?.Debug);
        }
        finally
        {
            for (var i = 0; i < variables.Length; i++)
            {
                Environment.SetEnvironmentVariable(variables[i], previousValues[i]);
            }
        }
    }
}
