using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Bravo.Host.Tests.Diagnostics;

public sealed class ExceptionDetailsTests
{
    private const string ExceptionMessage = "Something went wrong in an endpoint.";

    [Fact]
    public async Task Get_ReturnsProblemWithExceptionToCallerWithApiKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = new BravoHostOptions();
        await using var host = new BravoHostBuilder(options).Build();
        host.MapGet("/api/throw", ThrowException).RequireAuthorization();
        await host.StartAsync(cancellationToken);
        using var client = new HttpClient
        {
            BaseAddress = new Uri(host.Urls.Single()),
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        using var response = await client.GetAsync("/api/throw", cancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal((int)HttpStatusCode.InternalServerError, problem.Status);
        Assert.Contains("traceId", problem.Extensions);
        var exception = Assert.IsType<JsonElement>(problem.Extensions["exception"]);
        Assert.Equal(typeof(InvalidOperationException).ToString(), exception.GetProperty("type").GetString());
        Assert.Equal(ExceptionMessage, exception.GetProperty("message").GetString());
        Assert.Contains(nameof(ThrowException), exception.GetProperty("stackTrace").GetString());
        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task Get_ReturnsProblemWithoutExceptionToCallerWithoutApiKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = new BravoHostBuilder().Build();
        // Only a fault outside the API, such as one in the web UI's files, can throw without the key.
        host.MapGet("/throw", ThrowException);
        await host.StartAsync(cancellationToken);
        using var client = new HttpClient
        {
            BaseAddress = new Uri(host.Urls.Single()),
        };

        using var response = await client.GetAsync("/throw", cancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(ExceptionMessage, await response.Content.ReadAsStringAsync(cancellationToken));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal((int)HttpStatusCode.InternalServerError, problem.Status);
        Assert.Contains("traceId", problem.Extensions);
        Assert.DoesNotContain("exception", problem.Extensions);
        await host.StopAsync(cancellationToken);
    }

    private static void ThrowException()
    {
        throw new InvalidOperationException(ExceptionMessage);
    }
}
