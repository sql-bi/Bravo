using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.DataModel;
using Bravo.Core.Files;
using Dax.Vpax.Tools;
using TabularModel = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Provides the semantic models that the signed-in user can see in the Power BI service.
/// </summary>
internal sealed class ServiceSemanticModelProvider(
    ServiceSignInManager signInManager,
    ServiceClient client,
    IServiceEngineClient engineClient,
    AnalysisServicesModelProvider serverModelProvider)
    : IModelProvider
{
    private readonly ServiceClient _client = client;
    private readonly IServiceEngineClient _engineClient = engineClient;
    private readonly AnalysisServicesModelProvider _serverModelProvider = serverModelProvider;
    private readonly ServiceSignInManager _signInManager = signInManager;

    /// <summary>
    /// Finds the server that hosts an on-premises model, so that <see cref="AnalysisServicesModelProvider"/> can open
    /// the model. From then on, Bravo works with the server directly and no longer needs the user's account.
    /// </summary>
    public async Task<Result<AnalysisServicesModel>> FindServerModelAsync(
        string id,
        CancellationToken cancellationToken)
    {
        // Only the list has the connection string.
        var models = await GetSemanticModelsAsync(cancellationToken);
        if (!models.IsSuccess)
        {
            return models.Error;
        }

        var semanticModel = models.Value.FirstOrDefault(model => model.Id == id);

        return semanticModel?.ServerConnectionString is { } connectionString
            ? _serverModelProvider.AddSemanticModel(id, semanticModel.Name, connectionString)
            : ServiceErrors.SemanticModelNotFound();
    }

    /// <summary>
    /// Finds a semantic model by its name, among the ones that the user can see.
    /// </summary>
    public Task<Result<ServiceSemanticModel>> FindSemanticModelAsync(
        ServiceSemanticModelName name,
        CancellationToken cancellationToken)
    {
        return RunAsync(FindAsync, cancellationToken);

        async Task<Result<ServiceSemanticModel>> FindAsync(ServiceOperation operation)
        {
            var token = await operation.GetTokenAsync(cancellationToken);
            if (!token.IsSuccess)
            {
                return token.Error;
            }

            // The user's own organization can have a workspace and a semantic model with the same names. Bravo must not
            // open that one instead.
            if (!name.IsInOrganizationOf(token.Value))
            {
                return ServiceErrors.OtherOrganization;
            }

            var models = await GetSemanticModelsAsync(operation, cancellationToken);
            if (!models.IsSuccess)
            {
                return models.Error;
            }

            return models.Value.Where(name.Matches).ToArray() switch
            {
                [var model] => model,
                [] => ServiceErrors.SemanticModelNotFound(),
                _ => ServiceErrors.SemanticModelNameNotUnique,
            };
        }
    }

    public Task<Result<ServiceSemanticModel[]>> GetSemanticModelsAsync(CancellationToken cancellationToken)
    {
        return RunAsync(operation => GetSemanticModelsAsync(operation, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Returns the definition of a semantic model or, if the user can't read it, only its tables. It never reads the
    /// data.
    /// </summary>
    public Task<Result<ServiceSemanticModelContent>> GetContentAsync(string id, CancellationToken cancellationToken)
    {
        return RunAsync(
            id,
            (details, operation) => details.MetadataAccess == ServiceMetadataAccess.Granted
                ? ReadDefinitionAsync(details, operation, cancellationToken)
                : ReadTableListAsync(details, xmlaError: null, operation, cancellationToken),
            cancellationToken);
    }

    public Task<Result<string>> GetFileNameAsync(string id, CancellationToken cancellationToken)
    {
        return RunAsync<string>(
            id,
            (details, _) => Task.FromResult<Result<string>>(FileName.Create(details.Name)),
            cancellationToken);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(string id, CancellationToken cancellationToken)
    {
        return RunAsync(
            id,
            (details, operation) =>
                _engineClient.GetVpaxContentWithStatisticsAsync(details, operation, cancellationToken),
            cancellationToken);
    }

    public Task<Result<T>> ReadTablesAsync<T>(
        string id,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(id, ReadAsync, cancellationToken);

        async Task<Result<T>> ReadAsync(ServiceSemanticModelDetails details, ServiceOperation operation)
        {
            var result = await _engineClient.ReadTablesAsync(details, read, operation, cancellationToken);

            // The user may still be able to query the semantic model.
            return GetDeniedAccess(result.Error) is { } deniedAccess
                ? await _engineClient.ReadTablesAsync(
                    details with { MetadataAccess = deniedAccess },
                    read,
                    operation,
                    cancellationToken)
                : result;
        }
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        string id,
        Func<TabularModel, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(
            id,
            (details, operation) => _engineClient.UpdateModelAsync(details, update, operation, cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Returns the kind of access that an error of the XMLA endpoint denies, or <see langword="null"/> for any other
    /// error.
    /// </summary>
    private static ServiceMetadataAccess? GetDeniedAccess(Error? error)
    {
        return error?.Code switch
        {
            ServiceErrors.XmlaDisabledCode => ServiceMetadataAccess.XmlaDisabled,
            ServiceErrors.XmlaRefusedCode => ServiceMetadataAccess.XmlaRefused,
            _ => null,
        };
    }

    private Task<Result<ServiceSemanticModel[]>> GetSemanticModelsAsync(
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return operation.CallAsync(
            token => _client.GetSemanticModelsAsync(operation.ClusterAddress, token, cancellationToken),
            cancellationToken);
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

            return new ServiceSemanticModelContent(
                details.Name,
                details.MetadataAccess,
                details.IsReadOnly,
                model,
                Tables: []);
        }

        return GetDeniedAccess(content.Error) is { } deniedAccess
            ? await ReadTableListAsync(
                details with { MetadataAccess = deniedAccess },
                content.Error,
                operation,
                cancellationToken)
            : content.Error;
    }

    private async Task<Result<ServiceSemanticModelContent>> ReadTableListAsync(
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
                details.IsReadOnly,
                Model: null,
                tables.Value,
                xmlaError)
            : tables.Error;
    }

    /// <summary>
    /// Runs a function that uses a semantic model. It always asks the service for the model's details, because its
    /// name, its workspace or what the user can do with it may have changed.
    /// </summary>
    private Task<Result<T>> RunAsync<T>(
        string id,
        Func<ServiceSemanticModelDetails, ServiceOperation, Task<Result<T>>> function,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(FindModelAsync, cancellationToken);

        async Task<Result<T>> FindModelAsync(ServiceOperation operation)
        {
            var details = await operation.CallAsync(
                token => _client.GetSemanticModelDetailsAsync(id, operation.ClusterAddress, token, cancellationToken),
                cancellationToken);

            return details.IsSuccess ? await function(details.Value, operation) : details.Error;
        }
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
