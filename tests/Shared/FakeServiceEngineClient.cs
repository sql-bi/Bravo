using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.AnalysisServices;
using Bravo.Core.PowerBI.Service;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the engines of the Power BI service.
/// </summary>
internal sealed class FakeServiceEngineClient : FakeEngineClient, IServiceEngineClient
{
    private readonly ConcurrentQueue<Call> _calls = new();
    private readonly TaskCompletionSource _canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// The calls so far, each with the token that it used.
    /// </summary>
    public IReadOnlyList<Call> Calls => [.. _calls];

    public Task Canceled => _canceled.Task;

    public Task Started => _started.Task;

    /// <summary>
    /// Keeps the engines working until a test sets it to <see langword="false"/>.
    /// </summary>
    public bool IsWorking { get; set; }

    /// <summary>
    /// The result of <see cref="GetTablesAsync"/>.
    /// </summary>
    public Result<QueryableTable[]> TableList { get; set; } = new QueryableTable[]
    {
        new("Sales", RowCount: 12_527_442, IsDateTable: false, HasColumns: true),
        new("Date", RowCount: 4_018, IsDateTable: true, HasColumns: true),
        new("Empty", RowCount: 0, IsDateTable: false, HasColumns: false),
    };

    /// <summary>
    /// The result of the extractions. It's also what a test uses to deny the access to the definition of the model.
    /// </summary>
    public Result<VpaxTools.VpaxContent> VpaxContent { get; set; } = SampleVpaxFile.CreateContent();

    public Task<Result<QueryableTable[]>> GetTablesAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return RunAsync(nameof(GetTablesAsync), model, operation, () => TableList, cancellationToken);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return RunAsync(nameof(GetVpaxContentAsync), model, operation, () => VpaxContent, cancellationToken);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return RunAsync(
            nameof(GetVpaxContentWithStatisticsAsync),
            model,
            operation,
            () => VpaxContent,
            cancellationToken);
    }

    public async Task<Result<T>> ReadTablesAsync<T>(
        ServiceSemanticModelDetails model,
        Func<TableReader, Result<T>> read,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var call = await AddCallAsync(nameof(ReadTablesAsync), model, operation, cancellationToken);
        if (!call.IsSuccess)
        {
            return call.Error;
        }

        return model.MetadataAccess == ServiceMetadataAccess.Granted && !VpaxContent.IsSuccess
            ? VpaxContent.Error
            : await ReadTablesAsync(read, cancellationToken);
    }

    public async Task<Result<T>> UpdateModelAsync<T>(
        ServiceSemanticModelDetails model,
        Func<Model, Result<T>> update,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var call = await AddCallAsync(nameof(UpdateModelAsync), model, operation, cancellationToken);

        return call.IsSuccess ? await UpdateModelAsync(update, cancellationToken) : call.Error;
    }

    private async Task<Result> AddCallAsync(
        string method,
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        var token = await operation.GetTokenAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return token.Error;
        }

        _calls.Enqueue(new Call(method, model, token.Value.Value));
        _started.TrySetResult();

        return Result.Success;
    }

    private async Task<Result<T>> RunAsync<T>(
        string method,
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        Func<Result<T>> getResult,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var call = await AddCallAsync(method, model, operation, cancellationToken);
        if (!call.IsSuccess)
        {
            return call.Error;
        }

        using var registration = cancellationToken.Register(() => _canceled.TrySetResult());
        await WaitWhileAsync(() => IsWorking, cancellationToken);

        return getResult();
    }

    internal sealed record Call(string Method, ServiceSemanticModelDetails Model, string Token);
}
