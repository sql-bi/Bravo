using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class AccountPictureTests
{
    private readonly SignInScenario _scenario = new();
    private readonly IAccountPictureSource _source = Substitute.For<IAccountPictureSource>();
    private readonly AccountPicture _picture;

    public AccountPictureTests()
    {
        _picture = new AccountPicture(_scenario.SessionStore, _source);
    }

    [Theory]
    [InlineData("FFD8FFE000104A464946", "image/jpeg")]
    [InlineData("89504E470D0A1A0A0000000D", "image/png")]
    [InlineData("474946383961010001", "image/gif")]
    [InlineData("474946383761010001", "image/gif")]
    [InlineData("424D3A000000", "image/bmp")]
    public async Task GetDataUrlAsync_RasterImage_ReturnsDataUrlWithDetectedMediaType(
        string hex,
        string mediaType)
    {
        var bytes = Convert.FromHexString(hex);
        SetUpPicture(bytes);

        var dataUrl = await _picture.GetDataUrlAsync(TestContext.Current.CancellationToken);

        Assert.Equal($"data:{mediaType};base64,{Convert.ToBase64String(bytes)}", dataUrl);
    }

    // The web UI assigns the URL to an image element, so markup such as an SVG image or an HTML error page must
    // never become a data URL.
    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("<html><body>Not found</body></html>")]
    [InlineData("")]
    public async Task GetDataUrlAsync_NotARasterImage_ReturnsNull(string content)
    {
        SetUpPicture(Encoding.UTF8.GetBytes(content));

        var dataUrl = await _picture.GetDataUrlAsync(TestContext.Current.CancellationToken);

        Assert.Null(dataUrl);
    }

    [Fact]
    public async Task GetDataUrlAsync_ImageLargerThanOneMebibyte_ReturnsNull()
    {
        var bytes = new byte[(1024 * 1024) + 1];
        Convert.FromHexString("FFD8FF").CopyTo(bytes, 0);
        SetUpPicture(bytes);

        var dataUrl = await _picture.GetDataUrlAsync(TestContext.Current.CancellationToken);

        Assert.Null(dataUrl);
    }

    [Fact]
    public async Task GetDataUrlAsync_AccountHasNoPicture_ReturnsNull()
    {
        SetUpPicture(null);

        var dataUrl = await _picture.GetDataUrlAsync(TestContext.Current.CancellationToken);

        Assert.Null(dataUrl);
    }

    [Fact]
    public async Task GetDataUrlAsync_NotSignedIn_ThrowsSignInRequired()
    {
        var exception = await Assert.ThrowsAsync<BravoException>(
            () => _picture.GetDataUrlAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
    }

    private void SetUpPicture(byte[]? bytes)
    {
        var session = _scenario.SetUpExistingSession();
        _source.GetPictureAsync(session, Arg.Any<CancellationToken>()).Returns(bytes);
    }
}
