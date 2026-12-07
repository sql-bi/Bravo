using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// A proxy server for tests that listens on the loopback address. It forwards nothing. It responds to every
/// request itself, after an authentication challenge if it has one, and records the requests it receives. A
/// request that isn't sent through a proxy gets the same response, so the test proxy also serves as a test
/// server.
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
    /// Gets the authentication challenges that the proxy sends, one <c>Proxy-Authenticate</c> header each, such
    /// as <c>Basic realm="test"</c>. If the list is empty, the proxy requires no authentication.
    /// </summary>
    public IReadOnlyList<string> Challenges { get; init; } = [];

    /// <summary>
    /// Gets the credentials that satisfy the challenge when they're sent with the Basic scheme. If
    /// <see langword="null"/>, no credentials satisfy it.
    /// </summary>
    public NetworkCredential? Accepts { get; init; }

    /// <summary>
    /// Gets the status code with which the proxy refuses a <c>CONNECT</c> tunnel. If <see langword="null"/>,
    /// the proxy responds that the tunnel is established and then closes the connection.
    /// </summary>
    public HttpStatusCode? TunnelStatus { get; init; }

    /// <summary>
    /// Gets the response body for a request that isn't a <c>CONNECT</c> request.
    /// </summary>
    public string Body { get; init; } = "response from the test proxy";

    /// <summary>
    /// Gets the media type of the response body, such as <c>application/x-ns-proxy-autoconfig</c> for a proxy
    /// auto-configuration (PAC) script.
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

    /// <summary>
    /// Gets a loopback address that no connection can reach. Windows fails a connection to port 0 at once. A
    /// connection to a port that nothing listens on fails only after about two seconds, and another test
    /// could start listening on that port in the meantime.
    /// </summary>
    public static Uri UnreachableAddress { get; } = new("http://127.0.0.1:0/");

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
                _ = Task.Run(() => RespondAsync(client));
            }
        }
        catch (Exception) when (_stopping.IsCancellationRequested)
        {
            // DisposeAsync stopped the listener. How the pending accept fails depends on timing. It's canceled,
            // or it throws SocketException, ObjectDisposedException, or InvalidOperationException, because
            // TcpListener.Stop disposes the socket before it marks the listener as stopped.
        }
    }

    // The proxy handles one request per connection and closes the connection after the response.
    private async Task RespondAsync(TcpClient client)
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

                var response = GetResponse(head);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(response), _stopping.Token);
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or SocketException)
        {
            // The client closed the connection.
        }
    }

    private string GetResponse(string head)
    {
        var lines = head.Split("\r\n");
        var requestLine = lines[0].Split(' ');
        var authorization = GetHeader(lines, AuthorizationHeader);
        var hasAcceptedCredentials = IsAccepted(authorization);
        var request = new TestProxyRequest(
            requestLine[0],
            requestLine.ElementAtOrDefault(1) ?? string.Empty,
            authorization?.Split(' ')[0],
            GetHeader(lines, TraceParentHeader),
            hasAcceptedCredentials);
        lock (_requests)
        {
            _requests.Add(request);
        }

        if (Challenges.Count > 0 && !hasAcceptedCredentials)
        {
            var challenges = string.Concat(Challenges.Select(challenge => $"Proxy-Authenticate: {challenge}\r\n"));
            return FormatResponse("407 Proxy Authentication Required", string.Empty, challenges);
        }

        if (request.Method != "CONNECT")
        {
            return FormatResponse("200 OK", Body);
        }

        if (TunnelStatus is { } status)
        {
            return FormatResponse($"{(int)status} {status}", string.Empty);
        }

        return "HTTP/1.1 200 Connection established\r\n\r\n";
    }

    private static string? GetHeader(string[] lines, string name)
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

    private string FormatResponse(string status, string body, string headers = "")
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
