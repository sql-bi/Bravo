using Bravo.Core.PowerBI.Service;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class SemanticModelTests
{
    [Theory]
    [InlineData(SemanticModelAccess.XmlaEndpoint, SemanticModelConnectionMode.Supported)]
    [InlineData(SemanticModelAccess.OnPremisesAnalysisServices, SemanticModelConnectionMode.Supported)]
    [InlineData(SemanticModelAccess.ServiceOnly, SemanticModelConnectionMode.Supported)]
    [InlineData(SemanticModelAccess.AzureAnalysisServices, SemanticModelConnectionMode.UnsupportedAzureAnalysisServices)]
    public void ConnectionMode_AnyAccess_IsUnsupportedOnlyForAzureAnalysisServices(
        SemanticModelAccess access,
        SemanticModelConnectionMode expected)
    {
        var model = new SemanticModel
        {
            Id = "11111111-aaaa-bbbb-cccc-000000000001",
            Name = "Sales",
            Endorsement = SemanticModelEndorsement.None,
            Access = access,
        };

        Assert.Equal(expected, model.ConnectionMode);
    }
}
