using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Hosting;
using Bravo.Core.Policies;
using Bravo.Core.Updates;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.Updates;

public sealed class UpdateCheckServiceTests : IDisposable
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    private static readonly Func<CancellationToken, Task<HttpResponseMessage>> s_neverRespond = async cancellationToken =>
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("The delay ends only when it's canceled.");
    };

    private readonly TestUpdateFeed _feed = new();
    private readonly HttpClient _httpClient;
    private readonly IInstallationReader _installationReader = Substitute.For<IInstallationReader>();
    private readonly ISystemBeep _systemBeep = Substitute.For<ISystemBeep>();

    public UpdateCheckServiceTests()
    {
        _httpClient = new HttpClient(_feed);
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }

    [Theory]
    [InlineData("1.0.9805.22885", true)]
    [InlineData("1.1.0.187", true)]
    [InlineData("1.1.0.188", false)]
    [InlineData("1.2.0.12", false)]
    public async Task CheckForUpdateAsync_FeedVersion_IsNewerAndBeepsOnlyIfGreaterInAllFourParts(
        string fileVersion,
        bool isNewer)
    {
        var service = CreateService(fileVersion);

        var result = await service.CheckForUpdateAsync(TestContext.Current.CancellationToken);

        Assert.Equal(isNewer, result.IsNewer);
        Assert.Equal(new Version(1, 1, 0, 188), result.Version);
        _systemBeep.Received(isNewer ? 1 : 0).Play();
    }

    [Fact]
    public async Task CheckForUpdateAsync_PerUserCopyWithoutRuntime_ReturnsItsFileAndTheReleaseNotesOfTheFeed()
    {
        _installationReader.ReadContext().Returns(InstallationContext.PerUser);
        var service = CreateService(isSelfContained: false);

        var result = await service.CheckForUpdateAsync(TestContext.Current.CancellationToken);

        var expected = "https://github.com/sql-bi/Bravo/releases/download/v1.1.0/Bravo.1.1.0.x64-frameworkdependent-userinstaller.msi";
        Assert.Equal(new Uri(expected), result.DownloadAddress);
        Assert.Equal(new Uri("https://github.com/sql-bi/Bravo/releases/tag/v1.1.0"), result.ReleaseNotesAddress);
    }

    // The feed that is published today is UTF-16 with a byte order mark, and its Content-Type header has no
    // charset.
    [Fact]
    public async Task CheckForUpdateAsync_FeedInUtf16WithByteOrderMark_ReadsTheRelease()
    {
        byte[] content = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(TestUpdateFeed.Document)];
        _feed.Respond = _ => Task.FromResult(TestUpdateFeed.CreateResponse(content));
        var service = CreateService();

        var result = await service.CheckForUpdateAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new Version(1, 1, 0, 188), result.Version);
    }

    [Fact]
    public async Task CheckForUpdateAsync_AnyFeed_RequestsItWithTheCurrentTimeInTheQuery()
    {
        var service = CreateService();

        await service.CheckForUpdateAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new Uri($"{TestUpdateFeed.Address}?nocache={s_now.ToUnixTimeSeconds()}"), _feed.RequestUri);
    }

    // For example, a development feed in a storage account that requires a shared access signature.
    [Fact]
    public async Task CheckForUpdateAsync_FeedAddressHasAQuery_KeepsItAndAddsTheTime()
    {
        var service = CreateService(options: new UpdateCheckOptions { FeedAddress = new Uri($"{TestUpdateFeed.Address}?sig=abc") });

        await service.CheckForUpdateAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new Uri($"{TestUpdateFeed.Address}?sig=abc&nocache={s_now.ToUnixTimeSeconds()}"), _feed.RequestUri);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task CheckForUpdateAsync_ResponseIsNotSuccessful_ThrowsUpdateCheckFailed(HttpStatusCode status)
    {
        _feed.Respond = _ => Task.FromResult(new HttpResponseMessage(status));
        var service = CreateService();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => service.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.UpdateCheckFailed, exception.Code);
    }

    // For example, a proxy server that responds with its own sign-in page.
    [Fact]
    public async Task CheckForUpdateAsync_ResponseIsNotAFeed_ThrowsUpdateCheckFailedAndDoesNotBeep()
    {
        _feed.Respond = _ => Task.FromResult(TestUpdateFeed.CreateResponse(Encoding.UTF8.GetBytes("<html>Sign in</html>")));
        var service = CreateService();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => service.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.UpdateCheckFailed, exception.Code);
        _systemBeep.DidNotReceive().Play();
    }

    [Fact]
    public async Task CheckForUpdateAsync_RequestFailsWithAnUnknownCause_ThrowsUpdateCheckFailed()
    {
        _feed.Respond = _ => throw new HttpRequestException("The response ended prematurely.");
        var service = CreateService();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => service.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.UpdateCheckFailed, exception.Code);
    }

    // The application's message handler converts a failure whose cause it knows into a BravoException with the
    // error code for that cause, which the check reports instead of UpdateCheckFailed.
    [Fact]
    public async Task CheckForUpdateAsync_RequestFailsWithAKnownCause_ThrowsThatExceptionAndDoesNotBeep()
    {
        var cause = new BravoException(ErrorCode.ProxyAuthenticationRequired, "The proxy server requires authentication.");
        _feed.Respond = _ => throw cause;
        var service = CreateService();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => service.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        Assert.Same(cause, exception);
        _systemBeep.DidNotReceive().Play();
    }

    [Fact]
    public async Task CheckForUpdateAsync_CharsetIsUnknown_ThrowsUpdateCheckFailed()
    {
        _feed.Respond = _ =>
        {
            var response = TestUpdateFeed.CreateResponse(Encoding.UTF8.GetBytes(TestUpdateFeed.Document));
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "no-such-charset" };
            return Task.FromResult(response);
        };
        var service = CreateService();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => service.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.UpdateCheckFailed, exception.Code);
    }

    [Fact]
    public async Task CheckForUpdateAsync_NoResponseWithinTheClientTimeout_ThrowsServerUnreachable()
    {
        _feed.Respond = s_neverRespond;
        _httpClient.Timeout = TimeSpan.FromMilliseconds(1);
        var service = CreateService();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => service.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServerUnreachable, exception.Code);
    }

    // The web UI aborted the request. Nothing failed, and nobody waits for a response.
    [Fact]
    public async Task CheckForUpdateAsync_CallerCancels_IsCanceled()
    {
        _feed.Respond = s_neverRespond;
        var service = CreateService();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CheckForUpdateAsync(cancellation.Token));
    }

    // A development build started without --dev-update-feed.
    [Fact]
    public async Task CheckForUpdateAsync_NoFeedAddress_ThrowsUpdateCheckFailedAndSendsNothing()
    {
        var service = CreateService(options: new UpdateCheckOptions { FeedAddress = null });

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => service.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.UpdateCheckFailed, exception.Code);
        Assert.Null(_feed.RequestUri);
    }

    [Fact]
    public async Task CheckForUpdateAsync_PolicyDisablesTheCheck_ThrowsUpdateCheckDisabledAndSendsNothing()
    {
        var service = CreateService(policies: new ApplicationPolicies { UpdateCheckEnabled = false });

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => service.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.UpdateCheckDisabled, exception.Code);
        Assert.Null(_feed.RequestUri);
    }

    // A policy that enables the check blocks nothing. It makes the web UI check at startup, whatever the user
    // setting is.
    [Fact]
    public async Task CheckForUpdateAsync_PolicyEnablesTheCheck_ReadsTheFeed()
    {
        var service = CreateService(policies: new ApplicationPolicies { UpdateCheckEnabled = true });

        var result = await service.CheckForUpdateAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsNewer);
    }

    private UpdateCheckService CreateService(
        string fileVersion = "1.0.9805.22885",
        bool isSelfContained = true,
        ApplicationPolicies? policies = null,
        UpdateCheckOptions? options = null)
    {
        var environment = new BravoHostEnvironment
        {
            EnvironmentName = "Production",
            ApplicationVersion = "1.0.14",
            FileVersion = new Version(fileVersion),
            IsSelfContained = isSelfContained,
            ContentRootPath = AppContext.BaseDirectory,
            AppDataDirectory = AppContext.BaseDirectory,
        };

        return new UpdateCheckService(
            _httpClient,
            options ?? new UpdateCheckOptions { FeedAddress = new Uri(TestUpdateFeed.Address) },
            environment,
            policies ?? ApplicationPolicies.None,
            _installationReader,
            _systemBeep,
            new FakeTimeProvider(s_now));
    }
}
