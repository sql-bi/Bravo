using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Platform.Windows.Activation;

namespace Bravo.Platform.Windows.Tests.Activation;

/// <summary>
/// Registers a key for a single test on a thread of its own, as the application's main thread does, and
/// unregisters it on that thread when the test ends. The key belongs to the test, so no test redirects to the
/// instance of an application that a developer is running.
/// </summary>
/// <remarks>
/// <see cref="AppInstance.UnregisterKey"/> must run on the thread that registered the key, and a test with an
/// <see langword="await"/> doesn't stay on one thread.
/// </remarks>
internal sealed class RegisteredAppInstance : IDisposable
{
    private readonly TaskCompletionSource<AppInstance> _registered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _unregister = new();
    private readonly Thread _thread;

    public RegisteredAppInstance()
        : this(CreateKey())
    {
    }

    public RegisteredAppInstance(string key)
    {
        _thread = new Thread(() => Register(key)) { IsBackground = true };
        _thread.Start();

        Instance = _registered.Task.GetAwaiter().GetResult();
    }

    public AppInstance Instance { get; }

    /// <summary>
    /// Returns a key that no other test uses.
    /// </summary>
    public static string CreateKey()
    {
        return $"Bravo.Tests.{Guid.NewGuid():N}";
    }

    public void Dispose()
    {
        _unregister.Set();
        _thread.Join();
        _unregister.Dispose();
    }

    private void Register(string key)
    {
        AppInstance instance;
        try
        {
            instance = AppInstance.FindOrRegisterForKey(key);
        }
        catch (Exception exception)
        {
            _registered.SetException(exception);
            return;
        }

        using (instance)
        {
            if (!instance.IsCurrent)
            {
                _registered.SetException(new InvalidOperationException($"Another instance has registered the key '{key}'."));
                return;
            }

            _registered.SetResult(instance);
            _unregister.Wait();
        }
    }
}
