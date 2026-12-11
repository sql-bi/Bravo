using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Tests;

/// <summary>
/// Test-only routes. They sit outside <c>/api</c>, so a test can call them with or without the token.
/// </summary>
public static class TestApi
{
    public const string ExceptionRoute = "/test/exception";

    public const string EchoRoute = "/test/echo";

    public const string ExceptionMessage = "The test route failed.";

    public static IEndpointRouteBuilder MapTestApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(ExceptionRoute, ThrowException);
        endpoints.MapPost(EchoRoute, Echo);

        return endpoints;
    }

    private static string ThrowException()
    {
        throw new InvalidOperationException(ExceptionMessage);
    }

    private static EchoPayload Echo(EchoPayload payload)
    {
        return payload;
    }
}
