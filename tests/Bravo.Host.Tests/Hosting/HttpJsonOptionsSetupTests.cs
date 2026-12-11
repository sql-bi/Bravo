using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests.Hosting;

public sealed class HttpJsonOptionsSetupTests(BravoApplicationFixture fixture)
{
    [Fact]
    public async Task Response_OmitsNulls_AndWritesEnumsAsCamelCaseNames()
    {
        using var response = await PostEchoAsync("""{ "name": "Sales", "color": "darkBlue" }""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("Sales", json.GetProperty("name").GetString());
        Assert.Equal("darkBlue", json.GetProperty("color").GetString());
        Assert.False(json.TryGetProperty("note", out _));
    }

    [Theory]
    [InlineData("""{ "name": "Sales", "color": "darkBlue", "owner": "Contoso" }""")]
    [InlineData("""{ "color": "darkBlue" }""")]
    [InlineData("""{ "name": null, "color": "darkBlue" }""")]
    [InlineData("""{ "Name": "Sales", "color": "darkBlue" }""")]
    [InlineData("""{ "name": "Sales", "name": "Budget", "color": "darkBlue" }""")]
    [InlineData("""{ "name": "Sales", "color": 0 }""")]
    [InlineData("""{ "name": "Sales", "color": "purple" }""")]
    public async Task Request_ThatDoesNotMatchTheContract_IsBadRequest(string body)
    {
        using var response = await PostEchoAsync(body);

        await ProblemDetailsAssert.IsProblemAsync(response, HttpStatusCode.BadRequest);
    }

    private async Task<HttpResponseMessage> PostEchoAsync(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, MediaTypeNames.Application.Json);

        return await fixture.Client.PostAsync(TestApi.EchoRoute, content, TestContext.Current.CancellationToken);
    }
}
