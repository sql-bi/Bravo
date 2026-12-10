using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Bravo.Host.Tests.ErrorHandling;

public sealed class ErrorHandlingExtensionsTests(HostFixture host)
{
    [Theory]
    [InlineData("GET", "/api/no-such-route", HttpStatusCode.NotFound)]
    [InlineData("POST", "/api/bootstrap", HttpStatusCode.MethodNotAllowed)]
    public async Task RoutingError_ReturnsProblemDetails(string method, string path, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);

        var problem = await ReadProblemAsync(response);
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task UnhandledException_ReturnsProblemDetailsWithTheException()
    {
        using var response = await host.Client.GetAsync(
            HostFixture.FailingRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        var problem = await ReadProblemAsync(response);
        Assert.Equal(HostFixture.FailureMessage, problem.GetProperty("detail").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));

        var exception = problem.GetProperty("exception").GetString();
        Assert.StartsWith($"{typeof(InvalidOperationException).FullName}: {HostFixture.FailureMessage}", exception);
        Assert.Contains("   at ", exception);
    }

    [Fact]
    public async Task BadRequestException_KeepsItsStatus()
    {
        using var response = await host.Client.GetAsync(
            HostFixture.BadRequestRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await ReadProblemAsync(response);
        Assert.Equal(HostFixture.FailureMessage, problem.GetProperty("detail").GetString());
    }

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }
}
