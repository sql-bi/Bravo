using System;
using System.Collections.Generic;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// The state of one sign-in to the Power BI service: the account, its environment and cluster, the credential
/// that provides its access tokens, and the semantic models last listed for it.
/// </summary>
/// <remarks>
/// A session lasts until the next sign-in, the sign-out, or the end of the process. All per-account state lives
/// here, so none of it outlives the sign-in.
/// </remarks>
public sealed class ServiceSession
{
    // Never mutated after it's assigned, and replaced as a whole, so a reader on another thread sees either the old
    // list or the new one.
    private volatile Dictionary<string, SemanticModel> _cachedModels = [];

    public required SignedInAccount Account { get; init; }

    public required ServiceEnvironment Environment { get; init; }

    /// <summary>
    /// The address of the Power BI cluster that serves the account's tenant.
    /// </summary>
    public required Uri ClusterAddress { get; init; }

    public required IServiceCredential Credential { get; init; }

    /// <summary>
    /// Replaces the cached semantic models with <paramref name="models"/>.
    /// </summary>
    internal void CacheModels(IReadOnlyList<SemanticModel> models)
    {
        var modelsById = new Dictionary<string, SemanticModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var model in models)
        {
            // If the service ever repeats an ID, the first model wins.
            modelsById.TryAdd(model.Id, model);
        }

        _cachedModels = modelsById;
    }

    /// <summary>
    /// Returns the cached semantic model with <paramref name="semanticModelId"/>, or <see langword="null"/>.
    /// </summary>
    internal SemanticModel? FindCachedModel(string semanticModelId)
    {
        return _cachedModels.GetValueOrDefault(semanticModelId);
    }
}
