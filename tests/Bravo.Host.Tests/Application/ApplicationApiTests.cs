using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests.Application;

public sealed class ApplicationApiTests(BravoHostFixture fixture)
{
    private readonly BravoHostFixture _fixture = fixture;

    [Fact]
    public async Task GetApplication_ReturnsVersionAndCulture()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        using var response = await _fixture.Client.GetAsync("/api/application", cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The web UI reads a response as JSON only when its content type starts with "application/json;".
        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        var application = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>(cancellationToken);
        var expected = new Dictionary<string, string>
        {
            // The tests are built from the same commit as the host, so they get the same version.
            ["version"] = ThisAssembly.NuGetPackageVersion,
            ["culture"] = CultureInfo.CurrentCulture.IetfLanguageTag,
        };
        Assert.Equal(expected, application);
    }
}
