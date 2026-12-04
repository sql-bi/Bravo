using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

public sealed class HttpAccountPictureSourceTests
{
    private static readonly byte[] s_picture = Convert.FromHexString("FFD8FFE000104A464946");

    private readonly FakeServiceCredential _credential = new();

    [Fact]
    public async Task GetPictureAsync_AccountWithPicture_RequestsItFromEnvironmentServiceWithTokenAndReturnsBytes()
    {
        var handler = new ServiceHandler(_ => CreatePictureResponse(s_picture));
        var source = new HttpAccountPictureSource(new HttpClient(handler));

        var picture = await source.GetPictureAsync(_credential.CreateSession(), TestContext.Current.CancellationToken);

        Assert.Equal(s_picture, picture);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://api.bravo.test/powerbi/version/201606/resource/userPhoto/?userId=user%2Btag%40bravo.test",
            request.Address.AbsoluteUri);
        Assert.Equal($"Bearer {FakeServiceCredential.AccessToken}", request.Authorization);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetPictureAsync_NonSuccessStatus_ReturnsNull(HttpStatusCode status)
    {
        var source = new HttpAccountPictureSource(new HttpClient(new ServiceHandler(_ => ServiceHandler.Status(status))));

        var picture = await source.GetPictureAsync(_credential.CreateSession(), TestContext.Current.CancellationToken);

        Assert.Null(picture);
    }

    [Fact]
    public async Task GetPictureAsync_ContentLengthOverFourMebibytes_ReturnsNull()
    {
        var handler = new ServiceHandler(_ => CreatePictureResponse(new byte[(4 * 1024 * 1024) + 1]));
        var source = new HttpAccountPictureSource(new HttpClient(handler));

        var picture = await source.GetPictureAsync(_credential.CreateSession(), TestContext.Current.CancellationToken);

        Assert.Null(picture);
    }

    [Fact]
    public async Task GetPictureAsync_TokenRequiresSignIn_ThrowsSignInRequiredWithoutSendingRequest()
    {
        _credential.TokenException = new BravoException(ErrorCode.SignInRequired, "The account must sign in again.");
        var handler = new ServiceHandler(_ => CreatePictureResponse(s_picture));
        var source = new HttpAccountPictureSource(new HttpClient(handler));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => source.GetPictureAsync(_credential.CreateSession(), TestContext.Current.CancellationToken));

        Assert.Same(_credential.TokenException, exception);
        Assert.Empty(handler.Requests);
    }

    private static HttpResponseMessage CreatePictureResponse(byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }
}
