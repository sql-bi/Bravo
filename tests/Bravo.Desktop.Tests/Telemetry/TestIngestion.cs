using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Bravo.Desktop.Tests.Telemetry;

/// <summary>
/// A stand-in for the Application Insights ingestion endpoint that listens on the loopback address. It accepts
/// every telemetry item and keeps the decompressed request bodies. A test that uses it sends no telemetry item
/// to a real Application Insights resource.
/// </summary>
internal sealed class TestIngestion : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly List<string> _bodies = [];
    private readonly List<IReadOnlyDictionary<string, string>> _requestHeaders = [];
    private readonly SemaphoreSlim _received = new(0);

    public TestIngestion()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port: 0));

        // The Application Insights SDK compresses its requests with gzip.
        builder.Services.AddRequestDecompression();

        _app = builder.Build();
        _app.UseRequestDecompression();
        _app.Run(RespondAsync);
        _app.Start();

        Origin = _app.Urls.Single();
        ConnectionString = TelemetryOptions.CreateDevelopmentConnectionString(Origin);
    }

    /// <summary>
    /// Gets the origin of the endpoint, in the form that a connection string and
    /// <c>--dev-telemetry-endpoint</c> take.
    /// </summary>
    public string Origin { get; }

    /// <summary>
    /// Gets a connection string whose ingestion endpoint is this instance, with an instrumentation key that
    /// belongs to no Application Insights resource.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the endpoint rejects every request with status 503, as an
    /// ingestion endpoint that is temporarily unavailable does. The SDK then stores the items to send them
    /// later.
    /// </summary>
    public bool IsUnavailable { get; set; }

    /// <summary>
    /// Gets the decompressed bodies of the requests that the endpoint accepted, in the order in which they
    /// arrived.
    /// </summary>
    public IReadOnlyList<string> Bodies
    {
        get
        {
            lock (_bodies)
            {
                return [.. _bodies];
            }
        }
    }

    /// <summary>
    /// Gets the headers of the requests that the endpoint accepted, in the same order as <see cref="Bodies"/>.
    /// The header names are case-insensitive.
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, string>> RequestHeaders
    {
        get
        {
            lock (_bodies)
            {
                return [.. _requestHeaders];
            }
        }
    }

    /// <summary>
    /// Waits until the endpoint has accepted a telemetry item, and returns the only item it has accepted.
    /// </summary>
    public async Task<JsonElement> WaitForItemAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (Bodies.Count == 0)
        {
            await _received.WaitAsync(timeout.Token);
        }

        // A body has one JSON object per line.
        var items = Bodies.SelectMany(body => body.Split('\n', StringSplitOptions.RemoveEmptyEntries));

        return JsonDocument.Parse(Assert.Single(items)).RootElement;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _received.Dispose();
    }

    private async Task RespondAsync(HttpContext context)
    {
        if (IsUnavailable)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        // Copy the headers, because Kestrel reuses the collection for the next request.
        var headers = context.Request.Headers.ToDictionary(
            header => header.Key,
            header => header.Value.ToString(),
            StringComparer.OrdinalIgnoreCase);
        using var reader = new StreamReader(context.Request.Body);
        var body = await reader.ReadToEndAsync(context.RequestAborted);
        lock (_bodies)
        {
            _bodies.Add(body);
            _requestHeaders.Add(headers);
        }

        _received.Release();
        var count = body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        var result = new { itemsReceived = count, itemsAccepted = count, errors = Array.Empty<object>() };
        await context.Response.WriteAsJsonAsync(result, context.RequestAborted);
    }
}
