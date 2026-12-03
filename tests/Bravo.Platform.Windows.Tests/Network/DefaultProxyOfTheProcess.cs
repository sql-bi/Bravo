using System.Net.Http;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// The collection of the tests that change <see cref="HttpClient.DefaultProxy"/>, a value of the whole test
/// process.
/// </summary>
/// <remarks>
/// A test of this collection runs while no other test of the assembly runs, and puts the value back before it
/// ends: an HTTP client without a proxy of its own takes that value at its first request, and keeps it.
/// </remarks>
[CollectionDefinition(nameof(DefaultProxyOfTheProcess), DisableParallelization = true)]
public sealed class DefaultProxyOfTheProcess;
