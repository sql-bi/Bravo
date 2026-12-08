using System;
using Bravo.Core.PowerBIService;
using Xunit;

namespace Bravo.Core.Tests.PowerBIService;

public sealed class PowerBIEnvironmentTests
{
    // Microsoft Entra ID takes everything before the last slash as the resource, so a resource that ends with a
    // slash keeps it.
    [Theory]
    [InlineData("https://analysis.windows.net/powerbi/api", "https://analysis.windows.net/powerbi/api/.default")]
    [InlineData("https://analysis.bravo.test/", "https://analysis.bravo.test//.default")]
    public void Scope_Resource_IsTheResourceFollowedByDefault(string resource, string expected)
    {
        var environment = new PowerBIEnvironment
        {
            Name = "GlobalCloud",
            Description = "Power BI",
            Authority = new Uri("https://login.bravo.test/common"),
            ClientId = "11111111-2222-3333-4444-555555555555",
            Resource = resource,
            ServiceAddress = new Uri("https://api.bravo.test/"),
        };

        Assert.Equal(expected, environment.Scope);
    }
}
