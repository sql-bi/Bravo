using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Bravo.Api.Tests.PowerBI.Service;

public sealed class ServiceAccountEndpointsTests
{
    private const string DiscoverRoute = "/power-bi/service/environments/discover";
    private const string PictureRoute = "/power-bi/service/account/picture";

    // The response omits the authority, the client ID, and the addresses of each environment.
    [Fact]
    public async Task DiscoverServiceEnvironments_AccountInTwoClouds_ReturnsNameAndDescriptionOnly()
    {
        await using var api = await TestApi.StartAsync();
        var usGovernment = TestServiceAccount.Environment with
        {
            Name = "USGovCloud",
            Description = "Power BI for US Government",
        };
        api.ServiceDiscovery.DiscoverEnvironmentsAsync(TestServiceAccount.Email, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ServiceEnvironment>>([TestServiceAccount.Environment, usGovernment]));

        using var response = await PostDiscoverAsync(api, """{ "email": "user@bravo.test" }""");

        var expected = """
            [
              { "name": "GlobalCloud", "description": "Power BI" },
              { "name": "USGovCloud", "description": "Power BI for US Government" }
            ]
            """;
        await response.AssertOkJsonAsync(expected);
    }

    [Fact]
    public async Task DiscoverServiceEnvironments_UnknownAccount_ReturnsEmptyList()
    {
        await using var api = await TestApi.StartAsync();
        api.ServiceDiscovery.DiscoverEnvironmentsAsync(TestServiceAccount.Email, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ServiceEnvironment>>([]));

        using var response = await PostDiscoverAsync(api, """{ "email": "user@bravo.test" }""");

        var actual = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", actual.GetRawText());
    }

    [Fact]
    public async Task DiscoverServiceEnvironments_UnexpectedServiceResponse_Returns409WithErrorCode()
    {
        await using var api = await TestApi.StartAsync();
        var failure = new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned status 500.");
        api.ServiceDiscovery.DiscoverEnvironmentsAsync(TestServiceAccount.Email, Arg.Any<CancellationToken>())
            .ThrowsAsync(failure);

        using var response = await PostDiscoverAsync(api, """{ "email": "user@bravo.test" }""");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.ServiceRequestFailed), await response.ReadProblemCodeAsync());
    }

    [Theory]
    [MemberData(nameof(BodiesWithInvalidEmail))]
    public async Task DiscoverServiceEnvironments_InvalidEmail_Returns400WithoutCallingService(
        string body)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostDiscoverAsync(api, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.ServiceDiscovery.ReceivedCalls());
    }

    public static TheoryData<string> BodiesWithInvalidEmail => new()
    {
        "{}",
        """{ "email": "" }""",
        """{ "email": "not-an-email-address" }""",
        $$"""{ "email": "{{new string('a', 320)}}@bravo.test" }""",
    };

    [Fact]
    public async Task GetAccountPicture_PngPicture_ReturnsDataUrl()
    {
        await using var api = await TestApi.StartAsync();
        byte[] picture = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        await TestServiceAccount.SignInAsync(api);
        api.AccountPictureSource.GetPictureAsync(Arg.Any<ServiceSession>(), Arg.Any<CancellationToken>()).Returns(picture);

        using var response = await api.Client.GetAsync(PictureRoute, TestContext.Current.CancellationToken);

        var actual = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"data:image/png;base64,{Convert.ToBase64String(picture)}", actual.GetProperty("picture").GetString());
    }

    [Fact]
    public async Task GetAccountPicture_NoPicture_ReturnsEmptyObject()
    {
        await using var api = await TestApi.StartAsync();
        await TestServiceAccount.SignInAsync(api);
        api.AccountPictureSource.GetPictureAsync(Arg.Any<ServiceSession>(), Arg.Any<CancellationToken>())
            .Returns((byte[]?)null);

        using var response = await api.Client.GetAsync(PictureRoute, TestContext.Current.CancellationToken);

        var actual = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{}", actual.GetRawText());
    }

    [Fact]
    public async Task GetAccountPicture_NotSignedIn_Returns409WithoutCallingService()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync(PictureRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.SignInRequired), await response.ReadProblemCodeAsync());
        Assert.Empty(api.AccountPictureSource.ReceivedCalls());
    }

    private static async Task<HttpResponseMessage> PostDiscoverAsync(TestApi api, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        return await api.Client.PostAsync(DiscoverRoute, content, TestContext.Current.CancellationToken);
    }
}
