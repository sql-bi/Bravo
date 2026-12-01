using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Api.Problems;
using Xunit;

namespace Bravo.Api.Tests.Security;

/// <summary>
/// A request must have the loopback address in its <c>Host</c> header, or it is rejected: a web page that reaches
/// the port through a host name of its own (DNS rebinding) never gets a response from the API.
/// </summary>
public sealed class HostFilteringTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:54321")]
    public async Task Request_ThatNamesTheLoopbackAddress_IsAnswered(string host)
    {
        await using var api = await TestApi.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/options");
        request.Headers.Host = host;

        using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("bravo.example")]
    [InlineData("127.0.0.1.bravo.example")]
    public async Task Request_ThatNamesAnotherHost_IsAnswered400WithItsCode(string host)
    {
        await using var api = await TestApi.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/options");
        request.Headers.Host = host;

        using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.InvalidRequest), await response.ReadProblemCodeAsync());
    }
}
