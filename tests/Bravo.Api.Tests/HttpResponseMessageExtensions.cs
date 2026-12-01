using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Api.Tests;

internal static class HttpResponseMessageExtensions
{
    /// <summary>
    /// Reads the body as raw JSON, without deserializing it to the types of the API: a test reads what a client
    /// reads.
    /// </summary>
    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Returns the <c>code</c> member of a problem details body, or <see langword="null"/> if the response is not a
    /// problem details response.
    /// </summary>
    public static async Task<string?> ReadProblemCodeAsync(this HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json")
        {
            return null;
        }

        var problem = await response.ReadJsonAsync();
        return problem.GetProperty("code").GetString();
    }
}
