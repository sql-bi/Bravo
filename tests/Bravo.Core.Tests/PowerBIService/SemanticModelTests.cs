using Bravo.Core.PowerBIService;
using Xunit;

namespace Bravo.Core.Tests.PowerBIService;

public sealed class SemanticModelTests
{
    // A model without an XMLA endpoint is supported too, because the service runs queries on it.
    [Theory]
    [InlineData(SemanticModelAccess.XmlaEndpoint, SemanticModelConnectionMode.Supported)]
    [InlineData(SemanticModelAccess.OnPremisesAnalysisServices, SemanticModelConnectionMode.Supported)]
    [InlineData(SemanticModelAccess.ServiceOnly, SemanticModelConnectionMode.Supported)]
    [InlineData(SemanticModelAccess.AzureAnalysisServices, SemanticModelConnectionMode.UnsupportedAzureAnalysisServices)]
    public void ConnectionMode_Access_IsUnsupportedOnlyForAzureAnalysisServices(
        SemanticModelAccess access,
        SemanticModelConnectionMode expected)
    {
        var model = new SemanticModel
        {
            Id = "model-id",
            Name = "Sales",
            Endorsement = SemanticModelEndorsement.None,
            Access = access,
        };

        Assert.Equal(expected, model.ConnectionMode);
    }
}
