using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Api.Problems;
using Xunit;

namespace Bravo.Api.Tests.Security;

/// <summary>
/// A request must specify the loopback address in its <c>Host</c> header. A web page that reaches the port
/// through its own host name (DNS rebinding) gets no response from the API.
/// </summary>
public sealed class HostFilteringTests
{
    private const string Route = "/application";

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:54321")]
    public async Task Request_ThatNamesTheLoopbackAddress_Succeeds(string host)
    {
        await using var api = await TestApi.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, Route);
        request.Headers.Host = host;

        using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("bravo.example")]
    [InlineData("127.0.0.1.bravo.example")]
    public async Task Request_ThatNamesAnotherHost_Returns400WithItsCode(string host)
    {
        await using var api = await TestApi.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, Route);
        request.Headers.Host = host;

        using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.InvalidRequest), await response.ReadProblemCodeAsync());
    }
}
