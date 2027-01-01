using System;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceTokenTests
{
    [Theory]
    [InlineData("myorg", true)]
    [InlineData("MyOrg", true)]
    [InlineData("99999999-0000-0000-0000-00000000000A", true)]
    [InlineData("Contoso.com", true)]
    [InlineData("fabrikam.com", false)]
    [InlineData("toso.com", false)]
    [InlineData("11111111-0000-0000-0000-000000000000", false)]
    [InlineData("", false)]
    public void IsInOrganization_RecognizesOrganizationOfAccount(string organization, bool isInOrganization)
    {
        var token = new ServiceToken(
            "token",
            DateTimeOffset.MaxValue,
            "user@contoso.com",
            "99999999-0000-0000-0000-00000000000a",
            FakeServiceHandler.CreateCloud("GlobalCloud"));

        Assert.Equal(isInOrganization, token.IsInOrganization(organization));
    }
}
