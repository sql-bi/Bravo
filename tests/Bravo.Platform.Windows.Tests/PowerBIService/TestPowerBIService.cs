using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBIService;
using NSubstitute;

namespace Bravo.Platform.Windows.Tests.PowerBIService;

/// <summary>
/// Stands in for the Power BI service. It responds to requests in process with a function of the test, and records
/// them.
/// </summary>
internal sealed class TestPowerBIService(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond = respond;

    /// <summary>
    /// Gets an environment whose authority is <see cref="TestEntra.Authority"/> and whose service address is
    /// https://api.bravo.test/.
    /// </summary>
    public static PowerBIEnvironment Environment { get; } = new()
    {
        Name = "GlobalCloud",
        Description = "Power BI",
        Authority = new Uri(TestEntra.Authority),
        ClientId = "11111111-2222-3333-4444-555555555555",
        Resource = "https://analysis.bravo.test/powerbi/api",
        ServiceAddress = new Uri("https://api.bravo.test/"),
    };

    /// <summary>
    /// Gets the requests that the service received.
    /// </summary>
    public List<TestPowerBIServiceRequest> Requests { get; } = [];

    /// <summary>
    /// Returns the profile of an account signed in to <see cref="Environment"/>, whose cluster is
    /// https://cluster.bravo.test/. Without a credential, the account is user+tag@bravo.test, and its access token is
    /// test-access-token, which expires in 2999.
    /// </summary>
    public static PowerBIProfile CreateProfile(IPowerBICredential? credential = null)
    {
        if (credential is null)
        {
            // The Analysis Services client library refuses a token that has expired.
            credential = Substitute.For<IPowerBICredential>();
            credential.Account.Returns(new SignedInAccount { Id = "account-id", UserPrincipalName = "user+tag@bravo.test" });
            credential.GetAccessTokenAsync(Arg.Any<CancellationToken>())
                .Returns(new PowerBIAccessToken("test-access-token", new DateTimeOffset(2999, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        }

        return new PowerBIProfile
        {
            Environment = Environment,
            ClusterAddress = new Uri("https://cluster.bravo.test/"),
            Credential = credential,
            SignInMethod = SignInMethod.Broker,
        };
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    public static HttpResponseMessage Status(HttpStatusCode status)
    {
        return new HttpResponseMessage(status);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (Requests)
        {
            Requests.Add(new TestPowerBIServiceRequest(
                request.Method,
                request.RequestUri ?? throw new InvalidOperationException("The request has no URI."),
                request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.MediaType,
                body));
        }

        var response = _respond(request);
        response.RequestMessage = request;

        return response;
    }
}

/// <summary>
/// Represents a request that <see cref="TestPowerBIService"/> received. <c>Authorization</c> is the value of the
/// header with that name, such as <c>Bearer token</c>.
/// </summary>
internal sealed record TestPowerBIServiceRequest(
    HttpMethod Method,
    Uri Uri,
    string? Authorization,
    string? ContentType,
    string? Body);
