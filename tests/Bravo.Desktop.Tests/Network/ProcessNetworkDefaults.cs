using System.Diagnostics;
using System.Net.Http;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// The collection for the tests that set <see cref="HttpClient.DefaultProxy"/> and
/// <see cref="DistributedContextPropagator.Current"/>, as running the application does. Both belong to the whole test
/// process.
/// </summary>
/// <remarks>
/// A test in this collection runs while no other test in the assembly runs, and a
/// <see cref="ProcessNetworkDefaultsScope"/> restores both values after it. An HTTP client without a proxy of
/// its own would otherwise send another test's request through this test's proxy.
/// </remarks>
[CollectionDefinition(nameof(ProcessNetworkDefaults), DisableParallelization = true)]
public sealed class ProcessNetworkDefaults;
