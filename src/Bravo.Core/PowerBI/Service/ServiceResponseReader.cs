using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Reads the responses of the Power BI service. The exceptions that it throws say which request failed and what was
/// wrong with the response.
/// </summary>
internal static class ServiceResponseReader
{
    // A constructor parameter without a default value is a field that Bravo needs. If it's missing from the response,
    // these options make the deserialization fail.
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>
    /// Throws an <see cref="HttpRequestException"/> if the response has an error status code. Its message also gives
    /// the error code of the service.
    /// </summary>
    public static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var errorCode = await ReadErrorCodeAsync(response, cancellationToken);
        var message = $"Status: {(int)response.StatusCode} {response.ReasonPhrase}\n"
            + $"Error code: {errorCode ?? "none"}\n{DescribeRequest(response)}";

        throw new HttpRequestException(message, inner: null, response.StatusCode);
    }

    /// <summary>
    /// Returns the content of a successful response. Throws an <see cref="InvalidDataException"/> if it isn't in the
    /// expected format.
    /// </summary>
    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response, cancellationToken);

        try
        {
            return await response.Content.ReadFromJsonAsync<T>(s_jsonOptions, cancellationToken)
                ?? throw new JsonException("The response is null.");
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            throw new InvalidDataException($"{exception.Message}\n{DescribeRequest(response)}", exception);
        }
    }

    /// <summary>
    /// Describes the request that led to a response. Leaves out the query string, which can contain an email address.
    /// </summary>
    private static string DescribeRequest(HttpResponseMessage response)
    {
        var request = response.RequestMessage!;

        return $"Request: {request.Method} {request.RequestUri!.AbsolutePath}";
    }

    /// <summary>
    /// Determines whether an exception means that a response isn't valid JSON. .NET throws an
    /// <see cref="InvalidOperationException"/> if it doesn't support the character set of the response, which can be
    /// the web page of a proxy server.
    /// </summary>
    private static bool IsUnreadable(Exception exception)
    {
        return exception is JsonException or InvalidOperationException;
    }

    /// <summary>
    /// Returns the error code of the service, or <see langword="null"/> if the response doesn't have one.
    /// </summary>
    private static async Task<string?> ReadErrorCodeAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(cancellationToken);

            return error?.Code ?? error?.Error?.Code;
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            return null;
        }
    }

    private sealed record ErrorResponse(string? Code, ErrorResponse? Error);
}
