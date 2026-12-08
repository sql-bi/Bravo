using System.Diagnostics;
using System.Net.Http;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// The collection for the tests that set <see cref="HttpClient.DefaultProxy"/> and
/// <see cref="DistributedContextPropagator.Current"/>, as running the application does, or that change the
/// user's proxy settings in Windows. All of them belong to the whole test process.
/// </summary>
/// <remarks>
/// A test in this collection runs while no other test in the assembly runs. A
/// <see cref="ProcessNetworkDefaultsScope"/> restores the two values after it, and an
/// <c>InternetSettings</c> instance restores the proxy settings. An HTTP client without a proxy of its own,
/// such as the one of the Application Insights SDK, would otherwise send another test's request through this
/// test's proxy.
/// </remarks>
[CollectionDefinition(nameof(ProcessNetworkDefaults), DisableParallelization = true)]
public sealed class ProcessNetworkDefaults;
