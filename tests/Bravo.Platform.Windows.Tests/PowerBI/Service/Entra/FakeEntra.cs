using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service.Entra;

/// <summary>
/// Stands in for Microsoft Entra ID. It handles MSAL's requests in process, for the authority
/// <c>https://login.bravo.test/common</c>, and issues tokens for a single account.
/// </summary>
internal sealed class FakeEntra : HttpMessageHandler
{
    public const string Authority = "https://login.bravo.test/common";
    public const string AccessToken = "test-access-token";
    public const string UserPrincipalName = "user@bravo.test";

    private const string InstanceDiscoveryResponse = """
        {
          "tenant_discovery_endpoint": "https://login.bravo.test/common/v2.0/.well-known/openid-configuration",
          "api-version": "1.1",
          "metadata": [
            { "preferred_network": "login.bravo.test", "preferred_cache": "login.bravo.test", "aliases": ["login.bravo.test"] }
          ]
        }
        """;

    /// <summary>
    /// The URL of each request received, without its query string.
    /// </summary>
    public List<string> RequestUrls { get; } = [];

    /// <summary>
    /// The exception that every request throws. When <see langword="null"/>, requests get a response.
    /// </summary>
    public Exception? RequestException { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri ?? throw new InvalidOperationException("The request has no URI.");
        RequestUrls.Add(url.GetLeftPart(UriPartial.Path));
        if (RequestException is not null)
        {
            throw RequestException;
        }

        // MSAL sends an instance discovery request to the public cloud to check an authority it doesn't know.
        if (url.AbsolutePath.EndsWith("/discovery/instance", StringComparison.Ordinal))
        {
            return Task.FromResult(CreateJsonResponse(InstanceDiscoveryResponse));
        }

        if (url.AbsolutePath.EndsWith("/oauth2/v2.0/token", StringComparison.Ordinal))
        {
            var tokens = new
            {
                token_type = "Bearer",
                scope = "https://analysis.bravo.test/powerbi/api/.default",
                expires_in = 3600,
                ext_expires_in = 3600,
                access_token = AccessToken,
                refresh_token = "test-refresh-token",
                id_token = CreateIdToken(),
                client_info = ToBase64Url(new { uid = "account-uid", utid = "tenant-utid" }),
            };

            return Task.FromResult(CreateJsonResponse(JsonSerializer.Serialize(tokens)));
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    // MSAL reads the ID token's claims without validating its signature.
    private static string CreateIdToken()
    {
        var header = ToBase64Url(new { typ = "JWT", alg = "none" });
        var claims = ToBase64Url(new
        {
            aud = "11111111-2222-3333-4444-555555555555",
            iss = "https://login.bravo.test/tenant-utid/v2.0",
            oid = "account-uid",
            tid = "tenant-utid",
            preferred_username = UserPrincipalName,
            name = "Test User",
            ver = "2.0",
        });

        return $"{header}.{claims}.signature";
    }

    private static string ToBase64Url(object value)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(value);

        return Convert.ToBase64String(json).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static HttpResponseMessage CreateJsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
