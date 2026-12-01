using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// A test proxy that listens on the loopback address. It forwards nothing: it responds to every request itself,
/// after the authentication challenge if it has one, and records the requests that it receives. A request that
/// is not sent through a proxy gets the same response, so the test proxy also serves as a test server.
/// </summary>
internal sealed class TestProxy : IAsyncDisposable
{
    private const string AuthorizationHeader = "Proxy-Authorization:";
    private const string TraceParentHeader = "traceparent:";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopping = new();
    private readonly List<TestProxyRequest> _requests = [];
    private readonly Task _accepting;

    public TestProxy()
    {
        _listener.Start();
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        Address = new Uri($"http://127.0.0.1:{port}/");
        _accepting = Task.Run(AcceptAsync);
    }

    public Uri Address { get; }

    /// <summary>
    /// A loopback address with a port that nothing listens on: a connection to it is refused.
    /// </summary>
    public static Uri ClosedAddress()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return new Uri($"http://127.0.0.1:{port}/");
    }

    /// <summary>
    /// The authentication challenges that the proxy sends, one <c>Proxy-Authenticate</c> header each, such as
    /// <c>Basic realm="test"</c>. With none the proxy requests no authentication.
    /// </summary>
    public IReadOnlyList<string> Challenges { get; init; } = [];

    /// <summary>
    /// The credentials that satisfy the challenge when they are sent with the Basic scheme. With none, no
    /// credentials satisfy it.
    /// </summary>
    public NetworkCredential? Accepts { get; init; }

    /// <summary>
    /// The status code with which the proxy refuses a <c>CONNECT</c> tunnel. With none the proxy responds that the
    /// tunnel is established, and then closes the connection.
    /// </summary>
    public HttpStatusCode? TunnelStatus { get; init; }

    /// <summary>
    /// The response body for a request that is not a <c>CONNECT</c> request.
    /// </summary>
    public string Body { get; init; } = "answered by the proxy of the test";

    /// <summary>
    /// The media type of <see cref="Body"/>.
    /// </summary>
    public string ContentType { get; init; } = "text/plain; charset=utf-8";

    public IReadOnlyList<TestProxyRequest> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        _listener.Stop();
        await _accepting;
        _stopping.Dispose();
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync(_stopping.Token);
                _ = Task.Run(() => AnswerAsync(client));
            }
        }
        catch (OperationCanceledException)
        {
            // The test has ended.
        }
        catch (SocketException)
        {
            // The listener was stopped while it accepted.
        }
        catch (ObjectDisposedException)
        {
            // The listener was stopped as an accept began.
        }
        catch (InvalidOperationException)
        {
            // The listener was stopped before an accept began.
        }
    }

    // One request per connection: the connection is closed after the response.
    private async Task AnswerAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                var head = await ReadHeadAsync(stream, _stopping.Token);
                if (head is null)
                {
                    return;
                }

                var response = Answer(head);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(response), _stopping.Token);
            }
        }
        catch (Exception exception) when (exception is System.IO.IOException or OperationCanceledException or SocketException)
        {
            // The client closed the connection.
        }
    }

    private string Answer(string head)
    {
        var lines = head.Split("\r\n");
        var requestLine = lines[0].Split(' ');
        var authorization = Header(lines, AuthorizationHeader);
        var request = new TestProxyRequest(
            requestLine[0],
            requestLine.ElementAtOrDefault(1) ?? string.Empty,
            authorization?.Split(' ')[0],
            Header(lines, TraceParentHeader));
        lock (_requests)
        {
            _requests.Add(request);
        }

        if (Challenges.Count > 0 && !IsAccepted(authorization))
        {
            var challenges = string.Concat(Challenges.Select(challenge => $"Proxy-Authenticate: {challenge}\r\n"));
            return Response("407 Proxy Authentication Required", string.Empty, challenges);
        }

        if (request.Method != "CONNECT")
        {
            return Response("200 OK", Body);
        }

        if (TunnelStatus is { } status)
        {
            return Response($"{(int)status} {status}", string.Empty);
        }

        return "HTTP/1.1 200 Connection established\r\n\r\n";
    }

    private static string? Header(string[] lines, string name)
    {
        return lines.FirstOrDefault(line => line.StartsWith(name, StringComparison.OrdinalIgnoreCase))?[name.Length..].Trim();
    }

    private bool IsAccepted(string? authorization)
    {
        if (Accepts is null || authorization is null)
        {
            return false;
        }

        var pair = Encoding.UTF8.GetBytes($"{Accepts.UserName}:{Accepts.Password}");

        return authorization == $"Basic {Convert.ToBase64String(pair)}";
    }

    private string Response(string status, string body, string headers = "")
    {
        var length = Encoding.UTF8.GetByteCount(body);

        return $"HTTP/1.1 {status}\r\nContent-Type: {ContentType}\r\nContent-Length: {length}\r\n{headers}Connection: close\r\n\r\n{body}";
    }

    private static async Task<string?> ReadHeadAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken);
            if (read == 0)
            {
                return null;
            }

            length += read;
            var text = Encoding.Latin1.GetString(buffer, 0, length);
            var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end >= 0)
            {
                return text[..end];
            }
        }

        return null;
    }
}
