using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core;
using Bravo.Platform.Windows.SingleInstance;
using Bravo.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bravo.Tests.SingleInstance;

/// <summary>
/// The tests that need a UI thread. The others are in Bravo.Platform.Windows.Tests.
/// </summary>
public sealed class ApplicationInstanceTests : IDisposable
{
    private readonly string _applicationId = $"Bravo.Tests.{Guid.NewGuid():N}";
    private readonly ApplicationInstance _current;
    private readonly CancellationTokenSource _listening = new();
    private Task _listener = Task.CompletedTask;
    private int _receivedCount;

    public ApplicationInstanceTests()
    {
        _current = new ApplicationInstance(_applicationId);
    }

    public void Dispose()
    {
        _listening.Cancel();
        _current.Dispose();
        _listening.Dispose();
    }

    [Fact]
    public Task ListenAsync_DoesNotAnswerWhileWindowIsFrozen() => UIThread.RunAsync(async () =>
    {
        await StartListeningAsync();

        var impatient = StartOtherAsync(TimeSpan.FromSeconds(1));
        var patient = StartOtherAsync(TimeSpan.FromSeconds(10));
        Thread.Sleep(TimeSpan.FromSeconds(2));

        Assert.Equal("Bravo is already open but is not responding", (await impatient).Error?.Message);
        Assert.True((await patient).IsSuccess);
        Assert.Equal(1, _receivedCount);
    });

    [Fact]
    public Task ListenAsync_RepliesAfterWindowWasBusy() => UIThread.RunAsync(async () =>
    {
        await StartListeningAsync();
        await using var client = await new SingleInstancePipe(_applicationId).ConnectAsync();
        // Give the instance time to start reading.
        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

        // Block this thread for longer than a silent client can hold the pipe.
        var sending = client.WriteAsync("[]"u8.ToArray(), TestContext.Current.CancellationToken);
        Thread.Sleep(TimeSpan.FromSeconds(3));
        await sending;
        var reply = new byte[1];
        var length = await client.ReadAsync(reply, TestContext.Current.CancellationToken);

        // Without a reply, the client would send its arguments again.
        Assert.Equal(1, length);
        Assert.Equal(1, _receivedCount);
    });

    [Fact]
    public Task ListenAsync_IgnoresArgumentsThatArriveDuringClosing() => UIThread.RunAsync(async () =>
    {
        await StartListeningAsync();
        await using var client = await new SingleInstancePipe(_applicationId).ConnectAsync();
        // Give the instance time to start reading.
        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

        // Block this thread while the arguments arrive, so that the instance gets to them only after the cancellation.
        var sending = client.WriteAsync("[]"u8.ToArray(), TestContext.Current.CancellationToken);
        Thread.Sleep(TimeSpan.FromMilliseconds(200));
        _listening.Cancel();
        await sending;
        await _listener.WithTimeout();

        Assert.Equal(0, _receivedCount);
    });

    [Fact]
    public Task ListenAsync_AnswersWhileDialogIsOpen() => UIThread.RunAsync(async () =>
    {
        await StartListeningAsync();
        Application.EnableVisualStyles();
        var page = new TaskDialogPage();
        Result? result = null;
        page.Created += async (_, _) =>
        {
            result = await StartOtherAsync(TimeSpan.FromSeconds(10));
            page.BoundDialog!.Close();
        };

        TaskDialog.ShowDialog(page);

        Assert.True(result?.IsSuccess);
        Assert.Equal(1, _receivedCount);
    });

    private async Task StartListeningAsync()
    {
        await _current.RegisterOrRedirectAsync([], TimeSpan.FromSeconds(10));
        _listener = _current.ListenAsync((_, _) => _receivedCount++, NullLogger.Instance, _listening.Token);
    }

    private Task<Result> StartOtherAsync(TimeSpan timeout)
    {
        return Task.Run(async () =>
        {
            using var instance = new ApplicationInstance(_applicationId);

            return await instance.RegisterOrRedirectAsync([], timeout);
        });
    }
}
