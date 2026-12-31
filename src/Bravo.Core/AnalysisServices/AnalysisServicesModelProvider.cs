using System;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Provides the models on Analysis Services servers that the user has opened since Bravo started. The page knows only
/// their IDs, so it can never see a connection string or choose a server.
/// </summary>
internal sealed class AnalysisServicesModelProvider(
    IAnalysisServicesEngineClient engineClient,
    ApplicationSession session)
    : IModelProvider
{
    private readonly IAnalysisServicesEngineClient _engineClient = engineClient;
    private readonly ConcurrentDictionary<string, AnalysisServicesModel> _models = new();
    private readonly ApplicationSession _session = session;

    /// <summary>
    /// Adds the model of a database. The same server and database always give the same ID.
    /// </summary>
    public AnalysisServicesModel AddModel(string server, string database, string? reportName)
    {
        // Leave out Integrated Security. The Windows user is the default over TCP, and for a server in Azure the value
        // SSPI would prevent the library from asking for an account:
        // https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services#authentication-and-security-properties
        var builder = new AnalysisServicesConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = database,
            ApplicationName = _session.ApplicationName,
        };

        return AddModel(new AnalysisServicesModel(
            CreateId(server, database),
            reportName ?? database,
            builder.ConnectionString));
    }

    /// <summary>
    /// Adds the model that a connection string from the Power BI service refers to. If the model was already added,
    /// replaces its name and its connection string.
    /// </summary>
    public AnalysisServicesModel AddSemanticModel(string id, string name, string connectionString)
    {
        // The string belongs to the service, so don't parse it. If it already has an application name, the last one
        // wins.
        return AddModel(new AnalysisServicesModel(
            id,
            name,
            $"{connectionString};Application Name={_session.ApplicationName}"));
    }

    /// <inheritdoc cref="IAnalysisServicesEngineClient.GetContentAsync"/>
    public Task<Result<AnalysisServicesModelContent>> GetContentAsync(string id, CancellationToken cancellationToken)
    {
        return _engineClient.GetContentAsync(_models[id], cancellationToken);
    }

    public Task<Result<string>> GetFileNameAsync(string id, CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<string>>(FileName.Create(_models[id].Name));
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(string id, CancellationToken cancellationToken)
    {
        return _engineClient.GetVpaxContentWithStatisticsAsync(_models[id], cancellationToken);
    }

    public Task<Result<T>> ReadTablesAsync<T>(
        string id,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return _engineClient.ReadTablesAsync(_models[id], read, cancellationToken);
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        string id,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return _engineClient.UpdateModelAsync(_models[id], update, cancellationToken);
    }

    private static string CreateId(string server, string database)
    {
        // Neither name is case-sensitive.
        var name = $"{server}\n{database}".ToUpperInvariant();

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
    }

    private AnalysisServicesModel AddModel(AnalysisServicesModel model)
    {
        _models[model.Id] = model;

        return model;
    }
}
