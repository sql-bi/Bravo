using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Platform.Windows.SingleInstance;
using Bravo.Platform.Windows.Tests.Fakes;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Platform.Windows.Tests.SingleInstance;

public sealed class ApplicationInstanceTests : IDisposable
{
    private static readonly string[] s_args = ["--server=localhost:50000", "--database=Vendite è \"2026\""];
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    // Each test has its own ID, so that it never finds a real Bravo.
    private readonly string _applicationId = $"Bravo.Tests.{Guid.NewGuid():N}";
    private readonly ApplicationInstance _current;
    private readonly CancellationTokenSource _listening = new();
    private readonly FakeLogger _logger = new();
    private readonly SingleInstancePipe _pipe;
    private readonly ConcurrentQueue<string[]> _received = new();

    public ApplicationInstanceTests()
    {
        _current = new ApplicationInstance(_applicationId);
        _pipe = new SingleInstancePipe(_applicationId);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _listening.Cancel();
        _current.Dispose();
        _listening.Dispose();
    }

    [Fact]
    public async Task RegisterOrRedirectAsync_RegistersFirstInstanceForUserAndSession()
    {
        await RegisterCurrentAsync();

        Assert.True(_current.IsCurrent);
        Assert.True(_pipe.Exists);
    }

    [Fact]
    public async Task RegisterOrRedirectAsync_SendsArgumentsToCurrentInstance()
    {
        await RegisterCurrentAsync();
        _ = ListenAsync();

        foreach (var args in new[] { s_args, [], ["--other"] })
        {
            using var instance = new ApplicationInstance(_applicationId);
            var result = await instance.RegisterOrRedirectAsync(args, s_timeout);

            Assert.True(result.IsSuccess);
            Assert.False(instance.IsCurrent);
        }

        Assert.Equal([s_args, [], ["--other"]], _received);
        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public async Task RegisterOrRedirectAsync_RegistersOnlyOneOfSeveralInstances()
    {
        var instances = Enumerable.Range(0, 5).Select(_ => new ApplicationInstance(_applicationId)).ToArray();

        var registrations = instances
            .Select(instance => Task.Run(async () =>
            {
                var result = await instance.RegisterOrRedirectAsync(s_args, s_timeout);
                if (instance.IsCurrent)
                {
                    _ = instance.ListenAsync(OnRedirected, _logger, _listening.Token);
                }

                return result;
            }))
            .ToArray();
        var results = await Task.WhenAll(registrations);

        Assert.All(results, result => Assert.True(result.IsSuccess));
        Assert.Single(instances, instance => instance.IsCurrent);
        Assert.Equal(4, _received.Count);
        Array.ForEach(instances, instance => instance.Dispose());
    }

    [Fact]
    public async Task RegisterOrRedirectAsync_WaitsForInstanceThatIsNotListeningYet()
    {
        await RegisterCurrentAsync();
        using var instance = new ApplicationInstance(_applicationId);

        var redirection = instance.RegisterOrRedirectAsync(s_args, s_timeout);
        await Task.Delay(TimeSpan.FromMilliseconds(500), CancellationToken);
        _ = ListenAsync();

        Assert.True((await redirection).IsSuccess);
        Assert.Equal([s_args], _received);
    }

    [Fact]
    public async Task RegisterOrRedirectAsync_ReplacesInstanceThatCloses()
    {
        await RegisterCurrentAsync();
        var listening = ListenAsync();
        await _listening.CancelAsync();
        await listening;
        using var instance = new ApplicationInstance(_applicationId);

        var registration = instance.RegisterOrRedirectAsync(s_args, s_timeout);
        await Task.Delay(TimeSpan.FromMilliseconds(500), CancellationToken);
        var hasWaited = !registration.IsCompleted;
        _current.Dispose();

        Assert.True((await registration).IsSuccess);
        Assert.True(hasWaited);
        Assert.True(instance.IsCurrent);
        Assert.Empty(_received);
    }

    [Fact]
    public async Task RegisterOrRedirectAsync_ReportsInstanceThatDoesNotAnswer()
    {
        await RegisterCurrentAsync();
        using var instance = new ApplicationInstance(_applicationId);

        var result = await instance.RegisterOrRedirectAsync(s_args, TimeSpan.FromSeconds(1));

        Assert.Equal("Bravo is already open but is not responding", result.Error?.Message);
        Assert.False(instance.IsCurrent);
    }

    [Fact]
    public async Task RegisterOrRedirectAsync_ReportsBravo10AtOnce()
    {
        // The pipe that Bravo 1.0 creates.
        await using var pipe = new NamedPipeServerStream(
            _pipe.Name,
            PipeDirection.In,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.CurrentUserOnly);
        using var instance = new ApplicationInstance(_applicationId);

        var result = await instance.RegisterOrRedirectAsync(s_args, Timeout.InfiniteTimeSpan)
            .WaitAsync(s_timeout, CancellationToken);

        Assert.Equal("Bravo cannot switch to the window that is already open", result.Error?.Message);
        Assert.False(instance.IsCurrent);
    }

    /// <summary>
    /// Other versions of Bravo depend on these exact messages.
    /// </summary>
    [Fact]
    public async Task RegisterOrRedirectAsync_SendsArgumentsAsJsonAndWaitsForReply()
    {
        await using var pipe = new NamedPipeServerStream(
            _pipe.Name,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Message,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var instance = new ApplicationInstance(_applicationId);

        var redirection = instance.RegisterOrRedirectAsync(["--server=localhost:50000", "-dSales"], s_timeout);
        await pipe.WaitForConnectionAsync(CancellationToken);
        var buffer = new byte[1024];
        var length = await pipe.ReadAsync(buffer, CancellationToken);
        var hasWaited = !redirection.IsCompleted;
        await pipe.WriteAsync(new byte[] { 1 }, CancellationToken);

        Assert.True((await redirection).IsSuccess);
        Assert.True(hasWaited);
        Assert.Equal("""["--server=localhost:50000","-dSales"]""", Encoding.UTF8.GetString(buffer, 0, length));
    }

    [Fact]
    public async Task ListenAsync_ReadsArgumentsAsJsonAndReplies()
    {
        await RegisterCurrentAsync();
        _ = ListenAsync();

        var reply = await SendAsync("""["--server=localhost:50000","-dSales"]"""u8.ToArray());

        Assert.Equal([1], reply);
        Assert.Equal([["--server=localhost:50000", "-dSales"]], _received);
    }

    [Theory]
    [InlineData("SECRET")]
    [InlineData("null")]
    [InlineData("""["SECRET",null]""")]
    [InlineData("""{"server":"SECRET"}""")]
    [InlineData("""["SECRET"]["SECRET"]""")]
    public async Task ListenAsync_DropsClientThatSendsSomethingElse(string message)
    {
        await RegisterCurrentAsync();
        _ = ListenAsync();

        var reply = await SendAsync(Encoding.UTF8.GetBytes(message));

        Assert.Empty(reply);
        await AssertClientWasDroppedAsync($"Length: {message.Length} bytes.");
    }

    [Fact]
    public async Task ListenAsync_DropsClientThatSendsTooMuch()
    {
        await RegisterCurrentAsync();
        _ = ListenAsync();

        var reply = await SendAsync(Encoding.UTF8.GetBytes($"""["{new string('x', 64 * 1024)}"]"""));

        Assert.Empty(reply);
        await AssertClientWasDroppedAsync("Complete: False.");
    }

    [Fact]
    public async Task ListenAsync_DropsClientThatSendsNothing()
    {
        await RegisterCurrentAsync();
        _ = ListenAsync();

        await using var client = await _pipe.ConnectAsync();

        await AssertClientWasDroppedAsync(nameof(OperationCanceledException));
    }

    [Fact]
    public async Task ListenAsync_DropsClientThatDoesNotReadReply()
    {
        await RegisterCurrentAsync();
        _ = ListenAsync();

        await using var client = await _pipe.ConnectAsync();
        await client.WriteAsync("[]"u8.ToArray(), CancellationToken);

        await AssertClientWasDroppedAsync(nameof(OperationCanceledException), expectedCount: 1);
    }

    [Fact]
    public async Task ListenAsync_SurvivesClientThatLeftBefore()
    {
        await RegisterCurrentAsync();
        await using (await _pipe.ConnectAsync())
        {
        }

        _ = ListenAsync();

        await AssertClientWasDroppedAsync("Length: 0 bytes.");
    }

    [Fact]
    public async Task ListenAsync_AcceptsOnlyCurrentUser()
    {
        await RegisterCurrentAsync();
        await using var client = await _pipe.ConnectAsync();

        var security = client.GetAccessControl();

        using var identity = WindowsIdentity.GetCurrent();
        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));
        var rule = Assert.Single(rules.Cast<PipeAccessRule>());
        // An elevated process has a different owner, which keeps the two apart.
        Assert.Equal(identity.Owner, rule.IdentityReference);
        Assert.Equal(identity.Owner, security.GetOwner(typeof(SecurityIdentifier)));
    }

    [Fact]
    public async Task ListenAsync_KeepsNameBetweenClients()
    {
        await RegisterCurrentAsync();
        _ = ListenAsync();
        using var stopping = new CancellationTokenSource();
        var registrations = Task.Run(() => CountRegistrations(stopping.Token), CancellationToken);

        for (var i = 0; i < 100; i++)
        {
            Assert.Equal([1], await SendAsync("[]"u8.ToArray()));
        }

        await stopping.CancelAsync();
        Assert.Equal(0, await registrations);
    }

    [Fact]
    public async Task ListenAsync_ThrowsInOtherInstance()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(ListenAsync);
    }

    private int CountRegistrations(CancellationToken cancellationToken)
    {
        var count = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(_pipe.Name, PipeDirection.InOut, 1);
                count++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        return count;
    }

    /// <summary>
    /// The log must not contain the message, or the name of the pipe, which includes the user's SID.
    /// </summary>
    private async Task AssertClientWasDroppedAsync(string reason, int expectedCount = 0)
    {
        using var instance = new ApplicationInstance(_applicationId);
        var result = await instance.RegisterOrRedirectAsync(s_args, s_timeout);

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedCount + 1, _received.Count);
        Assert.Equal(s_args, _received.Last());
        var entry = Assert.Single(_logger.Entries);
        Assert.StartsWith("Warning: ", entry);
        Assert.Contains(reason, entry);
        Assert.DoesNotContain("SECRET", entry);
        Assert.DoesNotContain(_applicationId, entry);
    }

    private Task ListenAsync()
    {
        return _current.ListenAsync(OnRedirected, _logger, _listening.Token);
    }

    private void OnRedirected(string[] args, int processId)
    {
        // The other instances belong to this process too.
        Assert.Equal(Environment.ProcessId, processId);
        _received.Enqueue(args);
    }

    private async Task RegisterCurrentAsync()
    {
        var result = await _current.RegisterOrRedirectAsync([], s_timeout);

        Assert.True(result.IsSuccess);
    }

    /// <summary>
    /// Returns an empty reply if the client was dropped.
    /// </summary>
    private async Task<byte[]> SendAsync(byte[] message)
    {
        await using var client = await _pipe.ConnectAsync();
        var reply = new byte[16];
        try
        {
            await client.WriteAsync(message, CancellationToken);
            var length = await client.ReadAsync(reply, CancellationToken);

            return reply[..length];
        }
        catch (IOException)
        {
            return [];
        }
    }
}
