using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Tests.Updates;

/// <summary>
/// Responds in place of the server that hosts the update feed, so that no request of a test leaves the process.
/// By default, it responds with <see cref="Document"/>.
/// </summary>
internal sealed class TestUpdateFeed : HttpMessageHandler
{
    public const string Address = "https://feed.bravo.test/currentversion.json";

    public const string Document = """
        {
          "version": "1.1.0.188",
          "download": "https://github.com/sql-bi/Bravo/releases/download/v1.1.0/Bravo.1.1.0.x64.msi",
          "changelog": "https://github.com/sql-bi/Bravo/releases/tag/v1.1.0"
        }
        """;

    /// <summary>
    /// Gets or sets the function that creates the response to a request.
    /// </summary>
    public Func<CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
        _ => Task.FromResult(CreateResponse(Encoding.UTF8.GetBytes(Document)));

    /// <summary>
    /// Gets the URI of the last request, or <see langword="null"/> if the feed hasn't received a request.
    /// </summary>
    public Uri? RequestUri { get; private set; }

    /// <summary>
    /// Creates a response as Azure Blob Storage sends it. The <c>Content-Type</c> header is
    /// <c>application/json</c> without a charset, so only a byte order mark indicates the encoding.
    /// </summary>
    public static HttpResponseMessage CreateResponse(byte[] content)
    {
        var body = new ByteArrayContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = body };
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestUri = request.RequestUri;

        return Respond(cancellationToken);
    }
}
