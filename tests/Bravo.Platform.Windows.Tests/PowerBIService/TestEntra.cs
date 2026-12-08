using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Platform.Windows.Tests.PowerBIService;

/// <summary>
/// Stands in for Microsoft Entra ID. It handles the requests of the sign-in library in process, for the authority
/// <see cref="Authority"/>, and issues tokens for one account.
/// </summary>
internal sealed class TestEntra : HttpMessageHandler
{
    public const string Authority = "https://login.bravo.test/common/";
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

    private readonly ConcurrentQueue<(HttpStatusCode Status, string Json)> _tokenErrors = new();

    private int _tokenRequestCount;

    /// <summary>
    /// Gets the number of token requests that were received.
    /// </summary>
    public int TokenRequestCount => Volatile.Read(ref _tokenRequestCount);

    /// <summary>
    /// Gets or sets the exception that every request throws. When <see langword="null"/>, requests get a response.
    /// </summary>
    public Exception? RequestException { get; set; }

    /// <summary>
    /// Gets or sets the lifetime, in seconds, of the access tokens that are issued.
    /// </summary>
    public int ExpiresIn { get; set; } = 3600;

    /// <summary>
    /// Adds an error response with the specified JSON body to the responses to the next token requests.
    /// </summary>
    public void AddTokenError(string json, HttpStatusCode status = HttpStatusCode.BadRequest)
    {
        _tokenErrors.Enqueue((status, json));
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("The request has no URI.");
        if (RequestException is not null)
        {
            throw RequestException;
        }

        // The sign-in library checks an authority that it doesn't know with an instance discovery request.
        if (uri.AbsolutePath.EndsWith("/discovery/instance", StringComparison.Ordinal))
        {
            return Task.FromResult(TestPowerBIService.Json(InstanceDiscoveryResponse));
        }

        if (uri.AbsolutePath.EndsWith("/oauth2/v2.0/token", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref _tokenRequestCount);
            if (_tokenErrors.TryDequeue(out var error))
            {
                return Task.FromResult(TestPowerBIService.Json(error.Json, error.Status));
            }

            var tokens = new
            {
                token_type = "Bearer",
                scope = "https://analysis.bravo.test/powerbi/api/.default",
                expires_in = ExpiresIn,
                ext_expires_in = ExpiresIn,
                access_token = AccessToken,
                refresh_token = "test-refresh-token",
                id_token = CreateIdToken(),
                client_info = ToBase64Url(new { uid = "account-uid", utid = "tenant-utid" }),
            };

            return Task.FromResult(TestPowerBIService.Json(JsonSerializer.Serialize(tokens)));
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    // The sign-in library reads the claims of the ID token without validating its signature.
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
}
