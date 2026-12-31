using System;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceSemanticModelNameTests
{
    private const string Id = "11111111-0000-0000-0000-000000000000";

    [Theory]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/Finance", "myorg", "Finance")]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/Finance/", "myorg", "Finance")]
    [InlineData("POWERBI://api.powerbi.com/v1.0/myorg/Finance", "myorg", "Finance")]
    [InlineData("powerbi://api.powerbi.com/v1.0/contoso.com/Finance%20Team", "contoso.com", "Finance Team")]
    [InlineData("powerbi://api.powerbi.com/v1.0/contoso.com/Finance Team", "contoso.com", "Finance Team")]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/R%26D%2050%25%20%2F%20EU%3F%23", "myorg", "R&D 50% / EU?#")]
    // Power BI Desktop passes this address when the user edits a semantic model of the service.
    [InlineData($"powerbi://api.powerbi.com/v1.0/{Id}/Finance?readwrite", Id, "Finance")]
    public void TryParse_ReadsWorkspaceAddress(string address, string organization, string workspaceName)
    {
        Assert.True(ServiceSemanticModelName.TryParse(address, "Sales", out var name));

        Assert.Equal(new ServiceSemanticModelName(organization, workspaceName, "Sales"), name);
    }

    [Theory]
    [InlineData("powerbi://api.powerbi.com")]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg")]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/Finance/Sales")]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/Finance#1")]
    [InlineData("powerbi://api.powerbi.com/v2.0/contoso.com/home/myworkspace/user%40contoso.com")]
    [InlineData("asazure://westeurope.asazure.windows.net/v1.0/myorg/Finance")]
    [InlineData(@"SERVER\TABULAR")]
    [InlineData("")]
    public void TryParse_RejectsOtherAddress(string address)
    {
        Assert.False(ServiceSemanticModelName.TryParse(address, "Sales", out var name));

        Assert.Null(name);
    }

    [Theory]
    [InlineData("myorg", true)]
    [InlineData("MyOrg", true)]
    [InlineData("99999999-0000-0000-0000-00000000000A", true)]
    [InlineData("Contoso.com", true)]
    [InlineData("fabrikam.com", false)]
    [InlineData("toso.com", false)]
    [InlineData(Id, false)]
    [InlineData("", false)]
    public void IsInOrganizationOf_RecognizesOrganizationOfAccount(string organization, bool isInOrganization)
    {
        var token = new ServiceToken(
            "token",
            DateTimeOffset.MaxValue,
            "user@contoso.com",
            "99999999-0000-0000-0000-00000000000a",
            FakeServiceHandler.CreateCloud("GlobalCloud"));

        var name = new ServiceSemanticModelName(organization, "Finance", "Sales");

        Assert.Equal(isInOrganization, name.IsInOrganizationOf(token));
    }

    [Theory]
    [InlineData("Finance", "Sales", true)]
    [InlineData("FINANCE", "sales", true)]
    [InlineData("Finance", $"Sales-{Id}", true)]
    [InlineData("Finance", "Sales-22222222-0000-0000-0000-000000000000", false)]
    [InlineData("Finance", Id, false)]
    [InlineData("Finance", "Sale", false)]
    [InlineData("Marketing", "Sales", false)]
    public void Matches_ComparesNames(string workspaceName, string name, bool matches)
    {
        var model = CreateModel("Finance");

        Assert.Equal(matches, new ServiceSemanticModelName("myorg", workspaceName, name).Matches(model));
    }

    [Fact]
    public void Matches_ReturnsFalseWithoutWorkspaceName()
    {
        var model = CreateModel(workspaceName: null);

        Assert.False(new ServiceSemanticModelName("myorg", "Finance", "Sales").Matches(model));
    }

    private static ServiceSemanticModel CreateModel(string? workspaceName)
    {
        return new ServiceSemanticModel(
            Id,
            "Sales",
            workspaceName,
            Owner: null,
            ServiceEndorsement.None,
            ServerConnectionString: null);
    }
}
