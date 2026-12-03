using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Desktop.WebView;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// An HTTP server on the loopback address that records the client port of each TCP connection. It answers every
/// request of the web UI with status 200 and closes the connection, so each request opens a new one.
/// </summary>
internal sealed class ClientPortServer : IAsyncDisposable
{
    private static readonly byte[] s_response = Encoding.ASCII.GetBytes(
        $"HTTP/1.1 200 OK\r\nAccess-Control-Allow-Origin: {PageAddress.Origin}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<int> _clientPorts = new();
    private readonly Task _accepting;

    public ClientPortServer()
    {
        _listener.Start();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/");
        _accepting = Task.Run(AcceptAsync);
    }

    public Uri Address { get; }

    /// <summary>
    /// The client ports of the connections, in the order in which the server accepted them.
    /// </summary>
    public IReadOnlyList<int> ClientPorts => [.. _clientPorts];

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
                _clientPorts.Enqueue(((IPEndPoint)client.Client.RemoteEndPoint!).Port);
                _ = Task.Run(() => AnswerAsync(client));
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // The test has ended, and the listener was stopped.
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                // The request, a GET without a body, is read up to the blank line that ends its headers before the
                // connection is closed: closing a socket with unread data resets the connection, and the browser
                // could report the reset instead of the response.
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                string? line;
                do
                {
                    line = await reader.ReadLineAsync(_stopping.Token);
                }
                while (!string.IsNullOrEmpty(line));

                await stream.WriteAsync(s_response, _stopping.Token);
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The client closed the connection, or the test has ended.
        }
    }
}
