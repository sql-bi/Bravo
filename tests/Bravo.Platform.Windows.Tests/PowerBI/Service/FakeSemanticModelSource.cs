using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

/// <summary>
/// Returns the semantic models that the test supplies, instead of calling the Power BI service.
/// </summary>
internal sealed class FakeSemanticModelSource(params SemanticModel[] models) : ISemanticModelSource
{
    private readonly SemanticModel[] _models = models;

    /// <summary>
    /// Creates the model "Sales" in the workspace "Finance", with no endorsement.
    /// </summary>
    public static SemanticModel CreateModel(string id, SemanticModelAccess access)
    {
        return new SemanticModel
        {
            Id = id,
            Name = "Sales",
            WorkspaceName = "Finance",
            Endorsement = SemanticModelEndorsement.None,
            Access = access,
        };
    }

    public Task<IReadOnlyList<SemanticModel>> ListAsync(ServiceSession session, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<SemanticModel>>(_models);
    }
}
