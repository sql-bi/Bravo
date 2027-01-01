using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices.Servers;
using Xunit;

namespace Bravo.Core.Tests.AnalysisServices.Servers;

/// <summary>
/// Tests the real client without a server: nothing listens on port 1.
/// </summary>
public sealed class AnalysisServicesEngineClientTests
{
    private const string ClosedPort = "Data Source=127.0.0.1:1;Initial Catalog=Sales";

    private readonly AnalysisServicesEngineClient _client = new(new ApplicationSession());

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ClosedPort)]
    [InlineData(@"Data Source=a\b\c;Initial Catalog=Sales")]
    [InlineData("Data Source=server:;Initial Catalog=Sales")]
    [InlineData("Data Source=localhost:port;Initial Catalog=Sales")]
    [InlineData("Data Source=*;Initial Catalog=Sales")]
    [InlineData("Initial Catalog=Sales")]
    public async Task GetContent_ReturnsConnectionFailed(string connectionString)
    {
        var content = await _client.GetContentAsync(CreateModel(connectionString), CancellationToken);

        Assert.Equal("analysis-services/connection-failed", content.Error?.Code);
        Assert.NotNull(content.Error?.Exception);
    }

    [Theory]
    [InlineData("Data Source=127.0.0.1:1;User ID=someone;Password=secret-1")]
    [InlineData("Data Source=127.0.0.1:1;User ID=someone;Password=secret-1;Integrated Security=Unknown")]
    [InlineData("Data Source=http://127.0.0.1:1/olap/msmdpump.dll;User ID=someone;Password=secret-1")]
    public async Task GetContent_NeverPutsPasswordInError(string connectionString)
    {
        var content = await _client.GetContentAsync(CreateModel(connectionString), CancellationToken);

        // The page shows the exception.
        Assert.NotNull(content.Error?.Exception);
        Assert.DoesNotContain("secret-1", content.Error.Exception.ToString());
    }

    [Fact]
    public async Task GetContent_StopsWhenCanceled()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        var content = _client.GetContentAsync(CreateModel(ClosedPort), cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => content);
    }

    private static AnalysisServicesModel CreateModel(string connectionString)
    {
        return new AnalysisServicesModel("1", "Sales", connectionString);
    }
}
