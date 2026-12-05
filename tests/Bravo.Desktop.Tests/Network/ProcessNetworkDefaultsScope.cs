using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// Saves <see cref="HttpClient.DefaultProxy"/>, its credentials, and
/// <see cref="DistributedContextPropagator.Current"/>, and restores them when it's disposed.
/// </summary>
/// <remarks>
/// Running the application changes all three, and they belong to the whole test process. A test class that
/// runs the application is in the <see cref="ProcessNetworkDefaults"/> collection. It creates a scope before
/// each test and disposes it after the test.
/// </remarks>
internal sealed class ProcessNetworkDefaultsScope : IDisposable
{
    private readonly IWebProxy _defaultProxy = HttpClient.DefaultProxy;
    private readonly ICredentials? _defaultProxyCredentials;
    private readonly DistributedContextPropagator _propagator = DistributedContextPropagator.Current;

    public ProcessNetworkDefaultsScope()
    {
        _defaultProxyCredentials = _defaultProxy.Credentials;
    }

    public void Dispose()
    {
        // For the system proxy, the application keeps the proxy object and replaces only its credentials.
        HttpClient.DefaultProxy = _defaultProxy;
        _defaultProxy.Credentials = _defaultProxyCredentials;
        DistributedContextPropagator.Current = _propagator;
    }
}
