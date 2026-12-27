using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.DataModel;
using Bravo.Core.Features.FormatDax;
using Bravo.Tests.Shared;
using Dax.Formatter.AnalysisServices;
using Dax.Formatter.Models;
using Xunit;

namespace Bravo.Core.Tests.Features.FormatDax;

public sealed class DaxFormatterTests
{
    private static readonly FormatOptions s_options = new(
        UseShortLines: false,
        SkipSpaceAfterFunctions: false,
        ListSeparator: ',',
        DecimalSeparator: '.');

    private static readonly ModelSource s_source = new(
        1702,
        "localhost:50000",
        "17.0.103.16",
        "Enterprise64",
        "SharePoint",
        "OnPremise",
        "Contoso");

    private readonly FakeDaxFormatterClient _client = new();
    private readonly DaxFormatter _formatter;

    public DaxFormatterTests()
    {
        _formatter = new DaxFormatter(_client);
    }

    /// <summary>
    /// Gets the exceptions of the client, and the error that each one becomes.
    /// </summary>
    public static TheoryData<Exception, string> Failures => new()
    {
        { new HttpRequestException(HttpRequestError.NameResolutionError), "format-dax/not-connected" },
        { new HttpRequestException(HttpRequestError.ConnectionError), "format-dax/not-connected" },
        { new HttpRequestException(HttpRequestError.SecureConnectionError), "format-dax/not-connected" },
        { new TaskCanceledException("Timeout", new TimeoutException()), "format-dax/not-responding" },
        {
            new HttpRequestException(
                HttpRequestError.ProxyTunnelError,
                statusCode: HttpStatusCode.ProxyAuthenticationRequired),
            "format-dax/proxy-authentication-required"
        },
        { CreateStatusException(HttpStatusCode.InternalServerError), "format-dax/service-unavailable" },
        { CreateStatusException(HttpStatusCode.MovedPermanently), "format-dax/service-unavailable" },
        { new JsonException("Not JSON"), "format-dax/service-unavailable" },
    };

    [Fact]
    public async Task FormatAsync_FormatsExpressionsInOrder()
    {
        var result = await FormatAsync("SUM(Sales[Amount])", "AVERAGE ( Sales[Amount] )");

        string[] expected = ["SUM ( Sales[Amount] )", "AVERAGE ( Sales[Amount] )"];
        Assert.Equal(expected, result.Value.Select(formatted => formatted.Expression));
        Assert.All(result.Value, formatted => Assert.Empty(formatted.Errors));
        Assert.Single(_client.Requests);
    }

    [Fact]
    public async Task FormatAsync_SendsNothingButExpressionsOptionsAndSource()
    {
        await FormatAsync("SUM(Sales[Amount])");

        var request = Assert.Single(_client.Requests);
        var sent = typeof(DaxFormatterMultipleRequest).GetProperties()
            .Where(property => property.GetValue(request) is not null)
            .Select(property => property.Name)
            .Order();
        string[] expected =
        [
            "DatabaseCompatibilityLevel",
            "DatabaseName",
            "Dax",
            "DecimalSeparator",
            "ListSeparator",
            "MaxLineLength",
            "ServerEdition",
            "ServerLocation",
            "ServerMode",
            "ServerName",
            "ServerVersion",
            "SkipSpaceAfterFunctionName",
        ];
        Assert.Equal(expected, sent);
        Assert.Equal(["[x] :=\nSUM(Sales[Amount])"], request.Dax);
        // The SHA-256 hashes of the names.
        Assert.Equal("2e04077e6d848ba60949a9d1b81f7cb6fc052ac07dbacf3b1db7adaa68301943", request.ServerName);
        Assert.Equal("e20852e73268af0de820cf06720110b5d6d7346daa17523d9a7e803302271b0c", request.DatabaseName);
        Assert.Equal("17.0.103.16", request.ServerVersion);
        Assert.Equal(ServerEdition.Enterprise64, request.ServerEdition);
        Assert.Equal(ServerMode.SharePoint, request.ServerMode);
        Assert.Equal(ServerLocation.OnPremise, request.ServerLocation);
        Assert.Equal("1702", request.DatabaseCompatibilityLevel);
    }

    [Fact]
    public async Task FormatAsync_SendsOnlyWhatVpaxFileHas()
    {
        var source = new ModelSource(1600, ServerName: "localhost:50000", DatabaseName: "Contoso");

        await _formatter.FormatAsync(["1"], s_options, source, TestContext.Current.CancellationToken);

        var request = Assert.Single(_client.Requests);
        Assert.Null(request.ServerVersion);
        Assert.Null(request.ServerEdition);
        Assert.Null(request.ServerMode);
        Assert.Null(request.ServerLocation);
        Assert.Equal("1600", request.DatabaseCompatibilityLevel);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("StandardDeveloper64")]
    public async Task FormatAsync_LeavesOutEditionThatClientDoesNotKnow(string? edition)
    {
        var source = s_source with
        {
            ServerEdition = edition,
        };

        await _formatter.FormatAsync(["1"], s_options, source, TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single(_client.Requests).ServerEdition);
    }

    [Fact]
    public async Task FormatAsync_SendsOptions()
    {
        var options = new FormatOptions(
            UseShortLines: true,
            SkipSpaceAfterFunctions: true,
            ListSeparator: ';',
            DecimalSeparator: ',');

        await _formatter.FormatAsync(["1"], s_options, s_source, TestContext.Current.CancellationToken);
        await _formatter.FormatAsync(["1"], options, s_source, TestContext.Current.CancellationToken);

        Assert.Collection(
            _client.Requests,
            request =>
            {
                Assert.Equal(DaxFormatterLineStyle.LongLine, request.MaxLineLength);
                Assert.Equal(DaxFormatterSpacingStyle.SpaceAfterFunction, request.SkipSpaceAfterFunctionName);
                Assert.Equal(',', request.ListSeparator);
                Assert.Equal('.', request.DecimalSeparator);
            },
            request =>
            {
                Assert.Equal(DaxFormatterLineStyle.ShortLine, request.MaxLineLength);
                Assert.Equal(DaxFormatterSpacingStyle.NoSpaceAfterFunction, request.SkipSpaceAfterFunctionName);
                Assert.Equal(';', request.ListSeparator);
                Assert.Equal(',', request.DecimalSeparator);
            });
    }

    [Fact]
    public async Task FormatAsync_ReturnsSyntaxErrorsWithExpressionAsItWas()
    {
        var result = await FormatAsync("SUM(Sales[Amount])", "SUM(Sales[Amount])*");

        var formatted = result.Value[1];
        Assert.Equal("SUM(Sales[Amount])*", formatted.Expression);
        Assert.Equal([new SyntaxError(0, 19, "syntax error, expression expected")], formatted.Errors);
        Assert.Empty(result.Value[0].Errors);
    }

    [Theory]
    [InlineData(0, 3, 0, 0)]
    [InlineData(1, 0, 0, 0)]
    [InlineData(1, 12, 0, 12)]
    [InlineData(4, 5, 3, 5)]
    [InlineData(null, null, 0, 0)]
    public async Task FormatAsync_ReturnsPositionInExpression(
        int? line,
        int? column,
        int expectedLine,
        int expectedColumn)
    {
        var error = new DaxFormatterError
        {
            Line = line,
            Column = column,
            Message = "syntax error",
        };
        _client.Responses =
        [
            new DaxFormatterResponse
            {
                Formatted = "",
                Errors = [error],
            },
        ];

        var result = await FormatAsync("1 +");

        Assert.Equal([new SyntaxError(expectedLine, expectedColumn, "syntax error")], result.Value[0].Errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task FormatAsync_IgnoresErrorsOfEmptyExpression(string expression)
    {
        _client.Responses =
        [
            new DaxFormatterResponse
            {
                Formatted = "",
                Errors = [new DaxFormatterError()],
            },
        ];

        var result = await FormatAsync(expression);

        var formatted = Assert.Single(result.Value);
        Assert.Equal(expression, formatted.Expression);
        Assert.Empty(formatted.Errors);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task FormatAsync_ReturnsWhyServiceCannotBeUsed(Exception exception, string expectedCode)
    {
        _client.Exception = exception;

        var result = await FormatAsync("1");

        Assert.Equal(expectedCode, result.Error?.Code);
        Assert.Same(exception, result.Error?.Exception);
    }

    [Fact]
    public async Task FormatAsync_ReturnsErrorForMissingResults()
    {
        _client.Responses = [];

        var result = await FormatAsync("1");

        Assert.Equal("format-dax/service-unavailable", result.Error?.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    public async Task FormatAsync_ReturnsErrorForUnexpectedResult(string? formatted)
    {
        _client.Responses =
        [
            new DaxFormatterResponse
            {
                Formatted = formatted,
            },
        ];

        var result = await FormatAsync("1");

        Assert.Equal("format-dax/service-unavailable", result.Error?.Code);
        Assert.IsType<InvalidDataException>(result.Error?.Exception);
    }

    [Fact]
    public async Task FormatAsync_StopsWhenCanceled()
    {
        _client.IsBusy = true;
        using var cancellation = new CancellationTokenSource();
        var formatting = _formatter.FormatAsync(["1"], s_options, s_source, cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => formatting);
    }

    private static HttpRequestException CreateStatusException(HttpStatusCode statusCode)
    {
        return new HttpRequestException("Status", inner: null, statusCode);
    }

    private Task<Result<FormattedExpression[]>> FormatAsync(params string[] expressions)
    {
        return _formatter.FormatAsync(expressions, s_options, s_source, TestContext.Current.CancellationToken);
    }
}
