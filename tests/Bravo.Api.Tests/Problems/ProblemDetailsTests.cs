using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Api.Problems;
using Bravo.Core.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace Bravo.Api.Tests.Problems;

/// <summary>
/// Verifies that every error response has a problem details body with a code from
/// <see cref="ProblemCodes.All"/>, regardless of what caused the error.
/// </summary>
public sealed class ProblemDetailsTests
{
    private const string ExpectedErrorMessage = "The model was changed by another program.";
    private const string UnexpectedMessage = "The secret detail of a defect.";
    private const string CauseMessage = "The cause that the response does not tell.";

    public static TheoryData<ErrorCode> ErrorCodes => [.. Enum.GetValues<ErrorCode>()];

    [Theory]
    [MemberData(nameof(ErrorCodes))]
    public async Task BravoException_AnyErrorCode_Returns409WithItsCodeAndMessage(ErrorCode code)
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync($"/test/expected/{code}", TestContext.Current.CancellationToken);

        var problem = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(code.ToString(), problem.GetProperty("code").GetString());
        Assert.Equal(ExpectedErrorMessage, problem.GetProperty("detail").GetString());
    }

    // The response contains only the code and the message. The cause is in the log record that has the same
    // trace ID as the response.
    [Fact]
    public async Task BravoException_WithInnerException_IsLoggedAsAWarningWithItsCause()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/expected-with-cause", TestContext.Current.CancellationToken);

        var record = Assert.Single(api.Logs.Records, record => record.Category == typeof(BravoExceptionHandler).FullName);
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Equal(CauseMessage, record.Exception?.InnerException?.Message);
    }

    // BravoExceptionHandler handles the exception, so the exception handler middleware doesn't log it again as
    // an error.
    [Fact]
    public async Task BravoException_Handled_LogsNoError()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/expected-with-cause", TestContext.Current.CancellationToken);

        Assert.DoesNotContain(api.Logs.Records, record => record.Level >= LogLevel.Error);
    }

    // A use case anticipated the error, and the response says what happened. It isn't a defect to report.
    [Fact]
    public async Task BravoException_Handled_IsNotTracked()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/expected-with-cause", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        api.Telemetry.DidNotReceiveWithAnyArgs().TrackException(default!);
    }

    [Fact]
    public async Task UnexpectedException_InAHandler_IsLoggedAsAnErrorWithTheException()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/unexpected", TestContext.Current.CancellationToken);

        var record = Assert.Single(api.Logs.Records, record => record.Exception is not null);
        Assert.Equal(LogLevel.Error, record.Level);
        Assert.Equal(UnexpectedMessage, record.Exception?.Message);
    }

    [Fact]
    public async Task UnexpectedException_InAHandler_IsTrackedOnce()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/unexpected", TestContext.Current.CancellationToken);

        api.Telemetry.Received(1).TrackException(Arg.Is<Exception>(exception => exception.Message == UnexpectedMessage));
    }

    // After the response has started, the exception handler can't write a response, so the server closes the
    // connection. The middleware calls no exception handler, so the exception is only logged. No API route
    // starts its response before its handler returns.
    [Fact]
    public async Task UnexpectedException_AfterTheResponseStarted_IsLoggedAsAnErrorAndNotTracked()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        await Assert.ThrowsAnyAsync<Exception>(() => api.Client.GetStringAsync("/test/unexpected-after-start", TestContext.Current.CancellationToken));

        Assert.Contains(api.Logs.Records, record => record.Level == LogLevel.Error && record.Exception?.Message == UnexpectedMessage);
        api.Telemetry.DidNotReceiveWithAnyArgs().TrackException(default!);
    }

    [Fact]
    public async Task UnexpectedException_InAHandler_Returns500WithTheUnexpectedCode()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/unexpected", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.Unexpected), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task UnexpectedException_InAHandler_RevealsNothingAboutTheException()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/unexpected", TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(UnexpectedMessage, body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Validation_ValueOutOfRange_Returns400WithTheMemberAndTheValidationCode()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync("/events?after=-1", TestContext.Current.CancellationToken);

        var problem = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.ValidationFailed), problem.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Array, problem.GetProperty("errors").GetProperty("after").ValueKind);
    }

    [Theory]
    [InlineData("/events?after=soon")]
    [InlineData("/events?after=1.5")]
    public async Task Binding_ParameterOfTheWrongType_Returns400InvalidRequest(string route)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync(route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.InvalidRequest), await response.ReadProblemCodeAsync());
    }

    // In the Development environment, ASP.NET Core reports a parameter it can't bind by throwing an exception
    // instead of setting the status. The response must be the same in both environments.
    [Fact]
    public async Task Binding_ParameterOfTheWrongTypeInDevelopment_Returns400InvalidRequest()
    {
        await using var api = await TestApi.StartAsync(environmentName: Environments.Development);

        using var response = await api.Client.GetAsync("/events?after=soon", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.InvalidRequest), await response.ReadProblemCodeAsync());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task Binding_BodyThatTheRouteCannotRead_Returns400InvalidRequest(string body)
    {
        await using var api = await TestApi.StartAsync(MapBodyRoute);
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await api.Client.PutAsync("/test/body", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.InvalidRequest), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task Binding_BodyThatIsNotJson_Returns415WithItsCode()
    {
        await using var api = await TestApi.StartAsync(MapBodyRoute);
        using var content = new StringContent("theme=Dark", Encoding.UTF8, "text/plain");

        using var response = await api.Client.PutAsync("/test/body", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.UnsupportedMediaType), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task Routing_PathWithNoRoute_Returns404WithItsCode()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync("/no-such-route", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.NotFound), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task Routing_MethodThatTheRouteDoesNotAllow_Returns405WithItsCode()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.DeleteAsync("/application", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.MethodNotAllowed), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task StatusCode_WithoutACodeOfItsOwn_GetsHttpError()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/teapot", TestContext.Current.CancellationToken);

        Assert.Equal(nameof(ApiProblemCode.HttpError), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task Problem_WithAKnownCode_KeepsIt()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/known-code", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.NotFound), await response.ReadProblemCodeAsync());
    }

    // The codes are a closed set. The web UI has a text for each code and for no others.
    [Fact]
    public async Task Problem_WithAnUnknownCode_GetsTheCodeOfItsStatus()
    {
        await using var api = await TestApi.StartAsync(MapFailingRoutes);

        using var response = await api.Client.GetAsync("/test/unknown-code", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.HttpError), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task Problem_AnyError_HasTheStandardMembers()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync("/no-such-route", TestContext.Current.CancellationToken);

        var problem = await response.ReadJsonAsync();
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.Equal("Not Found", problem.GetProperty("title").GetString());
        Assert.StartsWith("https://", problem.GetProperty("type").GetString(), StringComparison.Ordinal);
    }

    private static void MapFailingRoutes(IEndpointRouteBuilder routes)
    {
        routes.MapGet("/test/expected/{code}", ThrowExpected);
        routes.MapGet("/test/expected-with-cause", ThrowExpectedWithCause);
        routes.MapGet("/test/unexpected", ThrowUnexpected);
        routes.MapGet("/test/unexpected-after-start", ThrowAfterTheResponseStartedAsync);
        routes.MapGet("/test/teapot", () => TypedResults.StatusCode(418));
        routes.MapGet("/test/known-code", () => ConflictWithCode(nameof(ApiProblemCode.NotFound)));
        routes.MapGet("/test/unknown-code", () => ConflictWithCode("NoSuchCode"));
    }

    private static void MapBodyRoute(IEndpointRouteBuilder routes)
    {
        routes.MapPut("/test/body", (TestBody body) => TypedResults.Ok(body));
    }

    private static string ThrowExpected(ErrorCode code)
    {
        throw new BravoException(code, ExpectedErrorMessage);
    }

    private static string ThrowExpectedWithCause()
    {
        throw new BravoException(ErrorCode.UpdateCheckFailed, ExpectedErrorMessage, new IOException(CauseMessage));
    }

    private static ProblemHttpResult ConflictWithCode(string code)
    {
        var extensions = new Dictionary<string, object?> { [ProblemCodes.MemberName] = code };

        return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, extensions: extensions);
    }

    private static string ThrowUnexpected()
    {
        throw new InvalidOperationException(UnexpectedMessage);
    }

    private static async Task ThrowAfterTheResponseStartedAsync(HttpContext context)
    {
        await context.Response.StartAsync(context.RequestAborted);
        throw new InvalidOperationException(UnexpectedMessage);
    }

    private sealed record TestBody(string Theme);
}
