using System;
using System.Net;
using System.Net.Http;
using System.Net.Mime;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests.ErrorHandling;

public sealed class ErrorHandlingExtensionsTests(BravoApplicationFixture fixture)
{
    [Fact]
    public async Task UnknownRoute_ReturnsNotFound()
    {
        using var response = await fixture.Client.GetAsync("/api/no-such-route", TestContext.Current.CancellationToken);

        await ProblemDetailsAssert.IsProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task WrongMethod_ReturnsMethodNotAllowed()
    {
        using var response = await fixture.Client.DeleteAsync(
            BravoApplicationFixture.AnyApiRoute, TestContext.Current.CancellationToken);

        await ProblemDetailsAssert.IsProblemAsync(response, HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task UnhandledException_WithToken_ReturnsTheException()
    {
        using var response = await fixture.Client.GetAsync(
            TestApi.ExceptionRoute, TestContext.Current.CancellationToken);

        var problem = await ProblemDetailsAssert.IsProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal(TestApi.ExceptionMessage, problem.Detail);

        var exception = problem.Extensions["exception"]?.ToString();
        Assert.StartsWith($"{typeof(InvalidOperationException).FullName}: {TestApi.ExceptionMessage}", exception);
        Assert.Contains(nameof(TestApi), exception);
    }

    [Fact]
    public async Task UnhandledException_WithoutToken_HidesTheException()
    {
        using var response = await fixture.AnonymousClient.GetAsync(
            TestApi.ExceptionRoute, TestContext.Current.CancellationToken);

        var problem = await ProblemDetailsAssert.IsProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Null(problem.Detail);
        Assert.False(problem.Extensions.ContainsKey("exception"));
    }

    [Fact]
    public async Task MalformedRequest_ReturnsBadRequestWithTheReason()
    {
        using var content = new StringContent("{", Encoding.UTF8, MediaTypeNames.Application.Json);

        using var response = await fixture.Client.PostAsync(
            TestApi.EchoRoute, content, TestContext.Current.CancellationToken);

        var problem = await ProblemDetailsAssert.IsProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.False(string.IsNullOrEmpty(problem.Detail));
    }
}
