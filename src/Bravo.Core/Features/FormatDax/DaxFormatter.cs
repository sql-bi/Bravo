using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.DataModel;
using Dax.Formatter;
using Dax.Formatter.AnalysisServices;
using Dax.Formatter.Models;

namespace Bravo.Core.Features.FormatDax;

/// <summary>
/// Formats DAX expressions with the DAX Formatter service.
/// </summary>
internal sealed class DaxFormatter(IDaxFormatterClient client)
{
    // The service formats an expression as a measure only if it has a name. The name gets a line of its own, so that
    // the errors in the expression keep their column.
    private const string Header = "[x] :=";

    private readonly IDaxFormatterClient _client = client;

    /// <summary>
    /// Formats all the expressions in a single request, and returns the results in the same order.
    /// </summary>
    public async Task<Result<FormattedExpression[]>> FormatAsync(
        IReadOnlyList<string> expressions,
        FormatOptions options,
        ModelSource source,
        CancellationToken cancellationToken)
    {
        var request = CreateRequest(expressions, options, source);

        try
        {
            var responses = await _client.FormatAsync(request, cancellationToken);
            if (responses.Count != expressions.Count)
            {
                throw new InvalidDataException(
                    $"The service returned {responses.Count} results for {expressions.Count} expressions.");
            }

            return expressions.Zip(responses, CreateFormattedExpression).ToArray();
        }
        catch (HttpRequestException exception)
        {
            return exception.StatusCode switch
            {
                null => FormatDaxErrors.NotConnected(exception),
                HttpStatusCode.ProxyAuthenticationRequired => FormatDaxErrors.ProxyAuthenticationRequired(exception),
                _ => FormatDaxErrors.ServiceUnavailable(exception),
            };
        }
        catch (TaskCanceledException exception) when (exception.InnerException is TimeoutException)
        {
            return FormatDaxErrors.NotResponding(exception);
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException)
        {
            return FormatDaxErrors.ServiceUnavailable(exception);
        }
    }

    /// <summary>
    /// Creates the request, in which the client replaces the names of the server and of the database with their hashes.
    /// </summary>
    private static DaxFormatterMultipleRequest CreateRequest(
        IReadOnlyList<string> expressions,
        FormatOptions options,
        ModelSource source)
    {
        return new DaxFormatterMultipleRequest
        {
            Dax = [.. expressions.Select(expression => $"{Header}\n{expression}")],
            MaxLineLength = options.UseShortLines ? DaxFormatterLineStyle.ShortLine : DaxFormatterLineStyle.LongLine,
            SkipSpaceAfterFunctionName = options.SkipSpaceAfterFunctions
                ? DaxFormatterSpacingStyle.NoSpaceAfterFunction
                : DaxFormatterSpacingStyle.SpaceAfterFunction,
            ListSeparator = options.ListSeparator,
            DecimalSeparator = options.DecimalSeparator,
            ServerName = source.ServerName,
            ServerVersion = source.ServerVersion,
            ServerEdition = ParseEnum<ServerEdition>(source.ServerEdition),
            ServerMode = ParseEnum<ServerMode>(source.ServerMode),
            ServerLocation = ParseEnum<ServerLocation>(source.ServerLocation),
            DatabaseName = source.DatabaseName,
            DatabaseCompatibilityLevel = source.CompatibilityLevel.ToString(CultureInfo.InvariantCulture),
        };
    }

    private static FormattedExpression CreateFormattedExpression(string expression, DaxFormatterResponse response)
    {
        // The service reports a syntax error for a measure without an expression, but there's nothing to format.
        if (string.IsNullOrWhiteSpace(expression))
        {
            return new FormattedExpression(expression, []);
        }

        if (response.Errors is { Count: > 0 } errors)
        {
            return new FormattedExpression(expression, [.. errors.Select(CreateSyntaxError)]);
        }

        return new FormattedExpression(RemoveHeader(response.Formatted), []);
    }

    private static SyntaxError CreateSyntaxError(DaxFormatterError error)
    {
        // The header takes the first line. An error there can only be about the start of the expression.
        return error.Line is > 0
            ? new SyntaxError(error.Line.Value - 1, error.Column ?? 0, error.Message)
            : new SyntaxError(0, 0, error.Message);
    }

    private static T? ParseEnum<T>(string? name)
        where T : struct, Enum
    {
        return Enum.TryParse<T>(name, out var value) ? value : null;
    }

    private static string RemoveHeader(string? formatted)
    {
        if (formatted is null || !formatted.StartsWith(Header, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The service returned something other than the formatted expression.");
        }

        return DaxExpression.Normalize(formatted[Header.Length..]);
    }
}
