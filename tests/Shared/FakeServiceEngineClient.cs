using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Service;
using Dax.Vpax.Tools;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the engines of the Power BI service. Every semantic model has the same content.
/// </summary>
internal sealed class FakeServiceEngineClient : IServiceEngineClient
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
    public Result<ServiceTable[]> Tables { get; set; } = new ServiceTable[]
    {
        new("Sales", RowCount: 12_527_442, IsDateTable: false, HasColumns: true),
        new("Date", RowCount: 4_018, IsDateTable: true, HasColumns: true),
        new("Empty", RowCount: 0, IsDateTable: false, HasColumns: false),
    };

    /// <summary>
    /// The result of <see cref="GetVpaxContentAsync"/>.
    /// </summary>
    public Result<VpaxTools.VpaxContent> VpaxContent { get; set; } = SampleVpaxFile.CreateContent();

    public Task<Result<ServiceTable[]>> GetTablesAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return RunAsync(nameof(GetTablesAsync), model, operation, () => Tables, cancellationToken);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return RunAsync(nameof(GetVpaxContentAsync), model, operation, () => VpaxContent, cancellationToken);
    }

    private async Task<Result<T>> RunAsync<T>(
        string method,
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        Func<Result<T>> getResult,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var token = await operation.GetTokenAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return token.Error;
        }

        _calls.Enqueue(new Call(method, model, token.Value.Value));
        _started.TrySetResult();
        using var registration = cancellationToken.Register(() => _canceled.TrySetResult());
        while (IsWorking)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }

        return getResult();
    }

    internal sealed record Call(string Method, ServiceSemanticModelDetails Model, string Token);
}
