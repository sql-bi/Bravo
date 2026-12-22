using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Host.Tests;

public sealed class BravoHostBuilderTests(BravoHostFixture fixture)
{
    private readonly BravoHostFixture _fixture = fixture;

    [Theory]
    [InlineData("/")]
    [InlineData("/api/application")]
    public async Task Get_RefusesRequestSentToAnotherHostName(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        // A page that uses DNS rebinding reaches Bravo under its own host name.
        request.Headers.Host = $"attacker.example:{_fixture.Client.BaseAddress!.Port}";

        using var response = await _fixture.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_AcceptsRequestSentToLocalhost()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Host = $"localhost:{_fixture.Client.BaseAddress!.Port}";

        using var response = await _fixture.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Get_ReturnsProblemForUnknownRoute()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The page still calls this route of the 1.x API at startup.
        using var response = await _fixture.Client.GetAsync("/api/GetOptions", cancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal((int)HttpStatusCode.NotFound, problem.Status);
        Assert.Contains("traceId", problem.Extensions);
    }

    [Fact]
    public async Task Post_ReturnsProblemForRouteThatOnlyAcceptsGet()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        using var response = await _fixture.Client.PostAsync("/api/application", content: null, cancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal("GET", response.Content.Headers.Allow.Single());
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal((int)HttpStatusCode.MethodNotAllowed, problem.Status);
        Assert.Contains("traceId", problem.Extensions);
    }

    [Fact]
    public void Build_RequiresApiKeyOnEveryEndpoint()
    {
        using var host = new BravoHostBuilder().Build();

        var endpoints = ((IEndpointRouteBuilder)host).DataSources.SelectMany(dataSource => dataSource.Endpoints);

        Assert.NotEmpty(endpoints);
        Assert.All(endpoints, endpoint =>
        {
            Assert.NotNull(endpoint.Metadata.GetMetadata<IAuthorizeData>());
            // AllowAnonymous on an endpoint overrides the authorization that its group requires.
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        });
    }

    [Fact]
    public void Build_AddsServicesOfCallerToHost()
    {
        var builder = new BravoHostBuilder();
        var service = new object();
        builder.Services.AddSingleton(service);

        using var host = builder.Build();

        Assert.Same(service, host.Services.GetRequiredService<object>());
    }

    [Fact]
    public void Build_GivesHostItsOptions()
    {
        var options = new BravoHostOptions();

        using var host = new BravoHostBuilder(options).Build();

        Assert.Same(options, host.Services.GetRequiredService<IOptions<BravoHostOptions>>().Value);
    }

    [Fact]
    public async Task StartAsync_ListensOnLoopbackAtPortChosenBySystem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = new BravoHostBuilder().Build();

        await host.StartAsync(cancellationToken);

        var address = new Uri(Assert.Single(host.Urls));
        Assert.Equal(Uri.UriSchemeHttp, address.Scheme);
        Assert.Equal(IPAddress.Loopback.ToString(), address.Host);
        Assert.NotEqual(0, address.Port);
        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task StartAsync_ListensOnPortFromOptions()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var port = GetFreePort();
        var options = new BravoHostOptions
        {
            Port = port,
        };
        await using var host = new BravoHostBuilder(options).Build();

        await host.StartAsync(cancellationToken);

        var address = new Uri(Assert.Single(host.Urls));
        Assert.Equal(port, address.Port);
        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task StopAsync_ReleasesPort()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = new BravoHostBuilder().Build();
        await host.StartAsync(cancellationToken);
        var port = new Uri(host.Urls.Single()).Port;

        await host.StopAsync(cancellationToken);

        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
    }

    [Fact]
    public async Task StopAsync_DoesNotWaitForIdleConnections()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = new BravoHostBuilder().Build();
        await host.StartAsync(cancellationToken);
        using var client = new HttpClient
        {
            BaseAddress = new Uri(host.Urls.Single()),
        };
        // The connection stays open after the response, as a browser's does.
        using var response = await client.GetAsync("/", cancellationToken);

        var stopwatch = Stopwatch.StartNew();
        await host.StopAsync(cancellationToken);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Stopping took {stopwatch.Elapsed}.");
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
