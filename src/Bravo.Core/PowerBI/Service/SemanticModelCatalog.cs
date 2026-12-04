using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Lists a session's semantic models and looks one up by ID.
/// </summary>
public sealed class SemanticModelCatalog(ISemanticModelSource source)
{
    private readonly ISemanticModelSource _source = source;

    /// <summary>
    /// Reads the semantic models of the account in <paramref name="session"/> from the Power BI service and
    /// caches them in the session for <see cref="GetAsync"/>.
    /// </summary>
    /// <exception cref="BravoException">
    /// The same errors as <see cref="ISemanticModelSource.ListAsync"/>.
    /// </exception>
    public async Task<IReadOnlyList<SemanticModel>> ListAsync(ServiceSession session, CancellationToken cancellationToken)
    {
        var models = await _source.ListAsync(session, cancellationToken).ConfigureAwait(false);

        session.CacheModels(models);

        return models;
    }

    /// <summary>
    /// Returns the semantic model with <paramref name="semanticModelId"/> from the models that the Power BI
    /// service lists for the account in <paramref name="session"/>.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SemanticModelNotFound"/>: the service doesn't list the model for the account.
    /// The same errors as <see cref="ISemanticModelSource.ListAsync"/>, when the list is read again.
    /// </exception>
    public async Task<SemanticModel> GetAsync(
        ServiceSession session,
        string semanticModelId,
        CancellationToken cancellationToken)
    {
        // A request identifies a model by ID only; everything a connection needs comes from the service's list.
        // Check the cached list first, so that an operation on an open model doesn't read the whole list from
        // the service every time.
        if (session.FindCachedModel(semanticModelId) is { } cached)
        {
            return cached;
        }

        // Read the list once more: the model may have been published or shared with the account since the last
        // read.
        await ListAsync(session, cancellationToken).ConfigureAwait(false);

        // The message omits the ID: the web UI displays the message, and the ID is unvalidated request text.
        return session.FindCachedModel(semanticModelId) ?? throw new BravoException(
            ErrorCode.SemanticModelNotFound,
            "The Power BI service does not list this semantic model for the signed-in account.");
    }
}
