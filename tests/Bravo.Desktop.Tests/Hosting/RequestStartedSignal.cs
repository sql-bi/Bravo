using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Bravo.Desktop.Tests.Hosting;

/// <summary>
/// Signals a test that the server has started processing a request for a specific path. From that point on,
/// the server must respond to the request no matter what the test does next, so the test doesn't need a delay.
/// </summary>
internal sealed class RequestStartedSignal : IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private const string RequestStarted = "Microsoft.AspNetCore.Hosting.HttpRequestIn.Start";

    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly IDisposable _subscription;
    private readonly string _path;

    public RequestStartedSignal(DiagnosticListener listener, string path)
    {
        _path = path;
        _subscription = listener.Subscribe(this);
    }

    public Task Started => _started.Task;

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Key == RequestStarted && value.Value is HttpContext context && context.Request.Path == _path)
        {
            _started.TrySetResult();
        }
    }

    public void OnCompleted()
    {
    }

    public void OnError(Exception error)
    {
    }

    public void Dispose()
    {
        _subscription.Dispose();
    }
}
