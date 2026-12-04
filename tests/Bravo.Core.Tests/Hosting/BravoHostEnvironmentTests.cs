using Bravo.Core.Hosting;
using Xunit;

namespace Bravo.Core.Tests.Hosting;

public sealed class BravoHostEnvironmentTests
{
    // If two releases had different identifiers, they would run as separate instances.
    private const string ReleaseApplicationId = "Bravo.BEA7871EE59F4086A72C06950412689B";

    [Fact]
    public void ApplicationId_ReleaseBuild_IsTheIdentifierOfEveryRelease()
    {
        var environment = CreateEnvironment("Production");

        Assert.False(environment.IsDevelopment());
        Assert.Equal(ReleaseApplicationId, environment.ApplicationId);
    }

    [Fact]
    public void ApplicationId_DevelopmentBuild_IsAnIdentifierOfItsOwn()
    {
        var environment = CreateEnvironment("Development");

        Assert.True(environment.IsDevelopment());
        Assert.NotEqual(ReleaseApplicationId, environment.ApplicationId);
    }

    private static BravoHostEnvironment CreateEnvironment(string environmentName)
    {
        return new BravoHostEnvironment
        {
            EnvironmentName = environmentName,
            ApplicationVersion = "1.1.0",
            ContentRootPath = @"C:\Program Files\Bravo",
            AppDataDirectory = @"C:\Tests\data",
        };
    }
}
