using Xunit;

namespace Bravo.Core.Tests;

public sealed class ApplicationSessionTests
{
    [Fact]
    public void ApplicationName_IdentifiesSession()
    {
        var session = new ApplicationSession();

        Assert.Equal($"Bravo-{session.Id}", session.ApplicationName);
        Assert.NotEqual(session.ApplicationName, new ApplicationSession().ApplicationName);
    }
}
