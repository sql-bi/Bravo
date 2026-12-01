using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.ApplicationInsights.Extensibility.Implementation;

namespace Bravo.Setup.Tests.Telemetry
{
    /// <summary>
    /// A test double of the Application Insights ingestion endpoint that listens on the loopback address. It
    /// accepts every telemetry item, serves each request on its own connection and stores the request bodies as
    /// received. No telemetry item of a test reaches a real Application Insights resource.
    /// </summary>
    internal sealed class TestIngestion : IDisposable
    {
        /// <summary>
        /// An instrumentation key that belongs to no Application Insights resource.
        /// </summary>
        public const string InstrumentationKey = "00000000-0000-0000-0000-000000000000";

        private static readonly string[] s_headerSeparator = { "\r\n" };
        private static readonly char[] s_lineSeparators = { '\r', '\n' };

        // The SDK reads only the status code of the response.
        private const string Answered = "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";

        private const string Continuing = "HTTP/1.1 100 Continue\r\n\r\n";

        private readonly TcpListener _listener;
        private readonly List<byte[]> _bodies = new List<byte[]>();
        private readonly Task _accepting;

        public TestIngestion()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            ConnectionString = ConnectionStringFor(((IPEndPoint)_listener.LocalEndpoint).Port);
            _accepting = Task.Run(() => Accept());
        }

        /// <summary>
        /// A connection string whose ingestion endpoint is this test double.
        /// </summary>
        public string ConnectionString { get; }

        /// <summary>
        /// The request bodies in the order of arrival, decompressed to text: the SDK compresses them with gzip.
        /// </summary>
        public IReadOnlyList<string> Bodies
        {
            get
            {
                lock (_bodies)
                {
                    return _bodies.Select(body => JsonSerializer.Deserialize(body)).ToList();
                }
            }
        }

        /// <summary>
        /// The telemetry items in the order of arrival. A request body has one item per line.
        /// </summary>
        public IReadOnlyList<XElement> Items
        {
            get
            {
                return Bodies
                    .SelectMany(body => body.Split(s_lineSeparators, StringSplitOptions.RemoveEmptyEntries))
                    .Select(line => JsonTree.Parse(Encoding.UTF8.GetBytes(line)))
                    .ToList();
            }
        }

        /// <summary>
        /// A connection string with <see cref="InstrumentationKey"/> whose ingestion endpoint is
        /// <paramref name="port"/> on the loopback address.
        /// </summary>
        public static string ConnectionStringFor(int port)
        {
            return $"InstrumentationKey={InstrumentationKey};IngestionEndpoint=http://127.0.0.1:{port}";
        }

        public void Dispose()
        {
            _listener.Stop();
            _accepting.Wait();
        }

        private void Accept()
        {
            try
            {
                while (true)
                {
                    var client = _listener.AcceptTcpClient();
                    _ = Task.Run(() => Answer(client));
                }
            }
            catch (Exception exception) when (exception is SocketException || exception is ObjectDisposedException || exception is InvalidOperationException)
            {
                // The test has ended, and the listener was stopped.
            }
        }

        // The body is stored before the response is sent: the sender waits for the response.
        private void Answer(TcpClient client)
        {
            try
            {
                using (client)
                {
                    var stream = client.GetStream();
                    var body = ReadBody(stream);
                    lock (_bodies)
                    {
                        _bodies.Add(body);
                    }

                    var response = Encoding.ASCII.GetBytes(Answered);
                    stream.Write(response, 0, response.Length);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is SocketException || exception is ObjectDisposedException)
            {
                // The sender closed the connection.
            }
        }

        private static byte[] ReadBody(NetworkStream stream)
        {
            var head = new List<byte>();
            while (!EndsWithBlankLine(head))
            {
                var value = stream.ReadByte();
                if (value < 0)
                {
                    throw new IOException("The connection ended before the head of the request.");
                }

                head.Add((byte)value);
            }

            var lines = Encoding.ASCII.GetString(head.ToArray()).Split(s_headerSeparator, StringSplitOptions.None);
            const string Prefix = "Content-Length:";
            var lengthLine = lines.FirstOrDefault(line => line.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase));
            var length = lengthLine == null ? 0 : int.Parse(lengthLine.Substring(Prefix.Length).Trim(), CultureInfo.InvariantCulture);

            // The test process has no CustomAction.config, so the sender sends "Expect: 100-continue" and waits for
            // this interim response before it sends the body.
            if (lines.Contains("Expect: 100-continue", StringComparer.OrdinalIgnoreCase))
            {
                var continuing = Encoding.ASCII.GetBytes(Continuing);
                stream.Write(continuing, 0, continuing.Length);
            }

            var body = new byte[length];
            var read = 0;
            while (read < length)
            {
                var count = stream.Read(body, read, length - read);
                if (count == 0)
                {
                    throw new IOException("The connection ended before the body of the request.");
                }

                read += count;
            }

            return body;
        }

        private static bool EndsWithBlankLine(List<byte> head)
        {
            var count = head.Count;
            return count >= 4 && head[count - 4] == '\r' && head[count - 3] == '\n' && head[count - 2] == '\r' && head[count - 1] == '\n';
        }
    }
}
