using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dax.Formatter;
using Dax.Formatter.Models;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the DAX Formatter service, so that no test sends anything to it. It only puts a space around
/// parentheses and after commas, and reports a syntax error for an expression that ends with an operator or that has
/// commas when the request says that semicolons separate the arguments.
/// </summary>
internal sealed class FakeDaxFormatterClient : IDaxFormatterClient
{
    private const string Header = "[x] :=";

    private readonly ConcurrentQueue<DaxFormatterMultipleRequest> _requests = new();

    /// <summary>
    /// What a request throws, if anything.
    /// </summary>
    public Exception? Exception { get; set; }

    /// <summary>
    /// Keeps the service from answering until a test sets it to <see langword="false"/>.
    /// </summary>
    public bool IsBusy { get; set; }

    /// <summary>
    /// Keeps only the first request waiting until a test sets it to <see langword="false"/>, so that the next ones
    /// overtake it.
    /// </summary>
    public bool IsFirstRequestSlow { get; set; }

    public IReadOnlyList<DaxFormatterMultipleRequest> Requests => [.. _requests];

    /// <summary>
    /// What the service answers, instead of formatting the expressions.
    /// </summary>
    public IReadOnlyList<DaxFormatterResponse>? Responses { get; set; }

    /// <summary>
    /// The expressions of each request, without the name that Bravo gives them.
    /// </summary>
    public IReadOnlyList<string[]> SentExpressions =>
        [.. _requests.Select(request => request.Dax.Select(RemoveHeader).ToArray())];

    public async Task<IReadOnlyList<DaxFormatterResponse>> FormatAsync(
        DaxFormatterMultipleRequest request,
        CancellationToken cancellationToken = default)
    {
        var isFirstRequest = _requests.IsEmpty;
        _requests.Enqueue(request);
        while (IsBusy || (isFirstRequest && IsFirstRequestSlow))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }

        if (Exception is not null)
        {
            throw Exception;
        }

        return Responses ?? [.. request.Dax.Select(dax => Format(RemoveHeader(dax), request.ListSeparator))];
    }

    public Task<DaxFormatterResponse?> FormatAsync(string expression, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<IReadOnlyList<DaxFormatterResponse>> FormatAsync(
        IEnumerable<string> expressions,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<DaxFormatterResponse?> FormatAsync(
        DaxFormatterSingleRequest request,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    private static DaxFormatterResponse Format(string expression, char? listSeparator)
    {
        var hasWrongSeparators = listSeparator == ';' && expression.Contains(',');
        // The service also refuses a name without an expression.
        if (expression.Length == 0 || expression.EndsWith('*') || hasWrongSeparators)
        {
            var error = new DaxFormatterError
            {
                Line = 1,
                Column = expression.Length,
                Message = "syntax error, expression expected",
            };

            return new DaxFormatterResponse
            {
                Formatted = "",
                Errors = [error],
            };
        }

        // Remove the spaces first, so that a formatted expression stays the same.
        var compact = expression.Replace(" ( ", "(").Replace(" )", ")").Replace(", ", ",");
        var formatted = compact.Replace("(", " ( ").Replace(")", " )").Replace(",", ", ");

        return new DaxFormatterResponse
        {
            Formatted = $"{Header}\r\n{formatted}\r\n",
            Errors = [],
        };
    }

    private static string RemoveHeader(string dax)
    {
        return dax[$"{Header}\n".Length..];
    }
}
