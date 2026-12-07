using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Platform.Windows.Activation;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Activation;

public sealed class AppInstanceTests
{
    // How long a test waits for an event that should happen at once.
    private static readonly TimeSpan s_eventTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public void FindOrRegisterForKey_KeyNotRegistered_ReturnsCurrentInstance()
    {
        var key = RegisteredAppInstance.CreateKey();

        using var instance = AppInstance.FindOrRegisterForKey(key);

        Assert.True(instance.IsCurrent);
        Assert.Equal(key, instance.Key);
    }

    [Fact]
    public void FindOrRegisterForKey_KeyRegisteredByAnotherInstance_ReturnsInstanceThatIsNotCurrent()
    {
        using var registered = new RegisteredAppInstance();

        using var instance = AppInstance.FindOrRegisterForKey(registered.Instance.Key);

        Assert.False(instance.IsCurrent);
        Assert.Equal(registered.Instance.Key, instance.Key);
    }

    // When a process ends without unregistering its key, as in a crash, Windows releases the mutex and closes
    // the pipe. A thread that ends while it owns the mutex has the same effect on the mutex.
    [Fact]
    public void FindOrRegisterForKey_InstanceEndedWithoutUnregistering_ReturnsCurrentInstance()
    {
        var key = RegisteredAppInstance.CreateKey();
        var thread = new Thread(() =>
        {
            var mutex = CreateMutex(key);
            mutex.WaitOne();
        });
        thread.Start();
        thread.Join();

        using var instance = AppInstance.FindOrRegisterForKey(key);

        Assert.True(instance.IsCurrent);
    }

    // The second instance registers on a thread of its own, so the test checks that the first instance released
    // its mutex and closed its pipe, not that its thread can take the mutex again.
    [Fact]
    public void UnregisterKey_CurrentInstance_LetsAnotherInstanceRegisterTheKey()
    {
        var key = RegisteredAppInstance.CreateKey();
        using var first = AppInstance.FindOrRegisterForKey(key);

        first.UnregisterKey();

        using var second = new RegisteredAppInstance(key);
        Assert.True(second.Instance.IsCurrent);
    }

    [Fact]
    public void Dispose_Twice_UnregistersTheKeyOnce()
    {
        var key = RegisteredAppInstance.CreateKey();
        var instance = AppInstance.FindOrRegisterForKey(key);

        instance.Dispose();
        instance.Dispose();

        using var registered = new RegisteredAppInstance(key);
        Assert.True(registered.Instance.IsCurrent);
    }

    // The tests run elevated on the CI runner and not elevated on a developer machine, so between them they check
    // both elevation levels.
    [Fact]
    public void GetNames_Key_MutexNameHasTheUserAndPipeNameHasTheSessionAndTheUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        var user = identity.User!.Value;
        var level = Environment.IsPrivilegedProcess ? ".Admin" : string.Empty;

        var (mutexName, pipeName) = AppInstance.GetNames("Bravo.Tests.Key");

        Assert.Equal($"Bravo.Tests.Key.{user}{level}", mutexName);
        Assert.Equal($"Bravo.Tests.Key.{process.SessionId}.{user}{level}", pipeName);
    }

    [Fact]
    public async Task RedirectActivationToAsync_CurrentInstanceListening_RaisesActivatedWithTheArguments()
    {
        using var registered = new RegisteredAppInstance();
        var activations = new ActivationRecorder(registered.Instance);
        var arguments = new AppActivationArguments
        {
            ServerName = "localhost:12345",
            DatabaseName = "db",
            ParentProcessId = 42,
            CommandLineErrors = ["Unrecognized command or argument '--unknown'."],
        };

        var redirected = await RedirectAsync(registered.Instance.Key, arguments);

        Assert.True(redirected);
        var activated = await activations.ReadAsync();
        Assert.Equal("localhost:12345", activated.ServerName);
        Assert.Equal("db", activated.DatabaseName);
        Assert.Equal(42, activated.ParentProcessId);
        Assert.Equal(["Unrecognized command or argument '--unknown'."], activated.CommandLineErrors);
    }

    [Fact]
    public async Task RedirectActivationToAsync_Twice_RaisesActivatedForEach()
    {
        using var registered = new RegisteredAppInstance();
        var activations = new ActivationRecorder(registered.Instance);

        await RedirectAsync(registered.Instance.Key, new AppActivationArguments { ServerName = "first" });
        await RedirectAsync(registered.Instance.Key, new AppActivationArguments { ServerName = "second" });

        // The instance raises each event on a thread of its own, so the events can arrive in either order.
        string?[] serverNames = [(await activations.ReadAsync()).ServerName, (await activations.ReadAsync()).ServerName];
        Assert.Contains("first", serverNames);
        Assert.Contains("second", serverNames);
    }

    [Fact]
    public async Task RedirectActivationToAsync_BeforeActivatedHasAHandler_RaisesActivatedWhenOneIsAdded()
    {
        using var registered = new RegisteredAppInstance();
        await RedirectAsync(registered.Instance.Key, new AppActivationArguments { ServerName = "early" });

        // The instance serves one client at a time and handles the arguments before it accepts the next client, so
        // once the second redirection has connected, the first is waiting for a handler.
        await RedirectAsync(registered.Instance.Key, new AppActivationArguments { ServerName = "second" });
        var activations = new ActivationRecorder(registered.Instance);

        string?[] serverNames = [(await activations.ReadAsync()).ServerName, (await activations.ReadAsync()).ServerName];
        Assert.Contains("early", serverNames);
    }

    [Fact]
    public async Task RedirectActivationToAsync_KeyRegisteredWithoutListening_ReturnsFalse()
    {
        var key = RegisteredAppInstance.CreateKey();
        using var owner = new MutexOwner(key);

        var redirected = await RedirectAsync(key, new AppActivationArguments());

        Assert.False(redirected);
    }

    // CurrentUserOnly makes a pipe that another user created, or that an elevated process created for a
    // non-elevated one, deny access.
    [Fact]
    public async Task RedirectActivationToAsync_PipeDeniesAccess_ReturnsFalse()
    {
        var key = RegisteredAppInstance.CreateKey();
        using var owner = new MutexOwner(key);
        await using var pipe = CreatePipeThatDeniesTheCurrentUser(AppInstance.GetNames(key).PipeName);

        var redirected = await RedirectAsync(key, new AppActivationArguments());

        Assert.False(redirected);
    }

    // Another version of the application can omit a member or send null for it.
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"serverName":null}""")]
    public async Task Activated_ArgumentsWithoutValues_IsRaisedWithEmptyArguments(string data)
    {
        using var registered = new RegisteredAppInstance();
        var activations = new ActivationRecorder(registered.Instance);

        await SendAsync(registered.Instance.Key, Encoding.UTF8.GetBytes(data));

        var activated = await activations.ReadAsync();
        Assert.Null(activated.ServerName);
        Assert.Null(activated.DatabaseName);
        Assert.Null(activated.ParentProcessId);
        Assert.Empty(activated.CommandLineErrors);
    }

    [Theory]
    [InlineData("not JSON")]
    [InlineData("""{"commandLineErrors":null}""")]
    [InlineData("")]
    public async Task Activated_DataThatIsNotArguments_IsNotRaisedAndTheNextRedirectionArrives(string data)
    {
        using var registered = new RegisteredAppInstance();
        var activations = new ActivationRecorder(registered.Instance);

        await SendAsync(registered.Instance.Key, Encoding.UTF8.GetBytes(data));
        await RedirectAsync(registered.Instance.Key, new AppActivationArguments { ServerName = "next" });

        Assert.Equal("next", (await activations.ReadAsync()).ServerName);
    }

    [Fact]
    public async Task Activated_DataLargerThanTheLimit_IsNotRaisedAndTheNextRedirectionArrives()
    {
        using var registered = new RegisteredAppInstance();
        var activations = new ActivationRecorder(registered.Instance);
        var data = Encoding.UTF8.GetBytes($$"""{"serverName":"{{new string('x', AppInstance.MaxArgumentsLength)}}"}""");

        try
        {
            await SendAsync(registered.Instance.Key, data);
        }
        catch (IOException)
        {
            // The instance stopped reading at the limit and disconnected before the write completed.
        }

        await RedirectAsync(registered.Instance.Key, new AppActivationArguments { ServerName = "next" });

        Assert.Equal("next", (await activations.ReadAsync()).ServerName);
    }

    // A client that connects and sends nothing can't keep the pipe from the next redirection longer than the
    // read timeout of the instance.
    [Fact]
    public async Task Activated_ClientThatSendsNothing_TheNextRedirectionArrives()
    {
        using var registered = new RegisteredAppInstance();
        var activations = new ActivationRecorder(registered.Instance);
        await using var silent = await ConnectAsync(registered.Instance.Key);

        var redirected = await RedirectAsync(registered.Instance.Key, new AppActivationArguments { ServerName = "next" });

        Assert.True(redirected);
        Assert.Equal("next", (await activations.ReadAsync()).ServerName);
    }

    private static async Task<bool> RedirectAsync(string key, AppActivationArguments arguments)
    {
        using var instance = AppInstance.FindOrRegisterForKey(key);
        Assert.False(instance.IsCurrent);

        return await instance.RedirectActivationToAsync(arguments);
    }

    private static async Task SendAsync(string key, byte[] data)
    {
        await using var pipe = await ConnectAsync(key);
        await pipe.WriteAsync(data, TestContext.Current.CancellationToken);
    }

    private static async Task<NamedPipeClientStream> ConnectAsync(string key)
    {
        var pipe = new NamedPipeClientStream(".", AppInstance.GetNames(key).PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(s_eventTimeout, TestContext.Current.CancellationToken);

        return pipe;
    }

    private static Mutex CreateMutex(string key)
    {
        return AppInstance.CreateMutex(AppInstance.GetNames(key).MutexName);
    }

    private static NamedPipeServerStream CreatePipeThatDeniesTheCurrentUser(string pipeName)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Deny));

        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.In,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 0,
            outBufferSize: 0,
            security);
    }

    /// <summary>
    /// Records the arguments of each <see cref="AppInstance.Activated"/> event.
    /// </summary>
    private sealed class ActivationRecorder
    {
        private readonly Channel<AppActivationArguments> _activations = Channel.CreateUnbounded<AppActivationArguments>();

        public ActivationRecorder(AppInstance instance)
        {
            instance.Activated += (_, arguments) => _activations.Writer.TryWrite(arguments);
        }

        public async Task<AppActivationArguments> ReadAsync()
        {
            return await _activations.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(s_eventTimeout);
        }
    }

    /// <summary>
    /// Owns the mutex of a key on a thread of its own, as an instance does that registered the key and doesn't
    /// listen for redirections.
    /// </summary>
    private sealed class MutexOwner : IDisposable
    {
        private readonly ManualResetEventSlim _owned = new();
        private readonly ManualResetEventSlim _release = new();
        private readonly Thread _thread;

        public MutexOwner(string key)
        {
            _thread = new Thread(() =>
            {
                using var mutex = CreateMutex(key);
                mutex.WaitOne();
                _owned.Set();
                _release.Wait();
                mutex.ReleaseMutex();
            })
            {
                IsBackground = true,
            };
            _thread.Start();
            _owned.Wait();
        }

        public void Dispose()
        {
            _release.Set();
            _thread.Join();
            _owned.Dispose();
            _release.Dispose();
        }
    }
}
