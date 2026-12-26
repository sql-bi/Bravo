using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Bravo.Host.Tests;

internal static class HttpResponseMessageExtensions
{
    public static async Task<JsonObject> ReadJsonAsync(this HttpResponseMessage response)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken);

        return json!;
    }

    /// <summary>
    /// Checks that a response reports an error as problem details, as every error of the API does, and returns them.
    /// </summary>
    public static async Task<ProblemDetails> ReadProblemAsync(
        this HttpResponseMessage response,
        HttpStatusCode statusCode)
    {
        Assert.Equal(statusCode, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.NotNull(problem);
        Assert.Equal((int)statusCode, problem.Status);
        Assert.Contains("traceId", problem.Extensions);

        return problem;
    }
}
