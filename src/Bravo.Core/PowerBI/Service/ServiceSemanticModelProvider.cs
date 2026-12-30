using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.DataModel;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Provides the semantic models that the signed-in user can see in the Power BI service.
/// </summary>
internal sealed class ServiceSemanticModelProvider(
    ServiceSignInManager signInManager,
    ServiceClient client,
    IServiceEngineClient engineClient)
{
    private readonly ServiceClient _client = client;
    private readonly IServiceEngineClient _engineClient = engineClient;
    private readonly ServiceSignInManager _signInManager = signInManager;

    public Task<Result<ServiceSemanticModel[]>> GetSemanticModelsAsync(CancellationToken cancellationToken)
    {
        return RunAsync(
            operation => operation.CallAsync(
                token => _client.GetSemanticModelsAsync(operation.ClusterAddress, token, cancellationToken),
                cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Returns the definition of a semantic model or, if the user can't read it, only its tables. It never reads the
    /// data.
    /// </summary>
    public Task<Result<ServiceSemanticModelContent>> GetContentAsync(string id, CancellationToken cancellationToken)
    {
        return RunAsync(operation => GetContentAsync(id, operation, cancellationToken), cancellationToken);
    }

    private async Task<Result<ServiceSemanticModelContent>> GetContentAsync(
        string id,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        var details = await operation.CallAsync(
            token => _client.GetSemanticModelDetailsAsync(id, operation.ClusterAddress, token, cancellationToken),
            cancellationToken);
        if (!details.IsSuccess)
        {
            return details.Error;
        }

        return details.Value.MetadataAccess == ServiceMetadataAccess.Granted
            ? await ReadDefinitionAsync(details.Value, operation, cancellationToken)
            : await ReadTablesAsync(details.Value, xmlaError: null, operation, cancellationToken);
    }

    /// <summary>
    /// Reads the definition of a semantic model. If the XMLA endpoint doesn't give access to it, reads only the tables,
    /// because the user may still be able to export their data.
    /// </summary>
    private async Task<Result<ServiceSemanticModelContent>> ReadDefinitionAsync(
        ServiceSemanticModelDetails details,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        var content = await _engineClient.GetVpaxContentAsync(details, operation, cancellationToken);
        if (content.IsSuccess)
        {
            var model = new Model(content.Value.DaxModel, content.Value.TomDatabase);

            return new ServiceSemanticModelContent(details.Name, details.MetadataAccess, model, Tables: []);
        }

        ServiceMetadataAccess? deniedAccess = content.Error.Code switch
        {
            ServiceErrors.XmlaDisabledCode => ServiceMetadataAccess.XmlaDisabled,
            ServiceErrors.XmlaRefusedCode => ServiceMetadataAccess.XmlaRefused,
            _ => null,
        };
        if (deniedAccess is null)
        {
            return content.Error;
        }

        details = details with { MetadataAccess = deniedAccess.Value };

        return await ReadTablesAsync(details, content.Error, operation, cancellationToken);
    }

    private async Task<Result<ServiceSemanticModelContent>> ReadTablesAsync(
        ServiceSemanticModelDetails details,
        Error? xmlaError,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        var tables = await _engineClient.GetTablesAsync(details, operation, cancellationToken);

        return tables.IsSuccess
            ? new ServiceSemanticModelContent(
                details.Name,
                details.MetadataAccess,
                Model: null,
                tables.Value,
                xmlaError)
            : tables.Error;
    }

    private async Task<Result<T>> RunAsync<T>(
        Func<ServiceOperation, Task<Result<T>>> function,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var start = await _signInManager.StartOperationAsync(cancellationToken);
        if (!start.IsSuccess)
        {
            return start.Error;
        }

        using var operation = start.Value;

        return await function(operation);
    }
}
