using System;
using System.Net.Http;
using Bravo.Core.Errors;
using Bravo.Core.Network;

namespace Bravo.Platform.Windows.PowerBI.Tabular;

/// <summary>
/// Maps an Analysis Services client library failure to the error that the web UI shows.
/// </summary>
internal static class TabularConnectionFailure
{
    /// <summary>
    /// Returns the error for <paramref name="exception"/>, thrown by a connection to
    /// <paramref name="dataSource"/>.
    /// </summary>
    /// <returns>
    /// The <see cref="BravoException"/> that the library wrapped, such as the one that asks the user to sign in
    /// again when the access token can't be refreshed. Otherwise, a <see cref="NetworkFailure"/> error if one of
    /// the library's HTTP requests didn't reach its server. Otherwise,
    /// <see cref="ErrorCode.ModelConnectionFailed"/>.
    /// </returns>
    public static BravoException ToBravoException(Exception exception, string dataSource)
    {
        // The library wraps every failure in an exception of its own, with the cause as an inner exception.
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is BravoException bravoException)
            {
                return bravoException;
            }

            if (current is HttpRequestException requestException
                && TryParseUri(dataSource) is { } address
                && NetworkFailure.TryCreate(requestException, address) is { } networkFailure)
            {
                return networkFailure;
            }
        }

        return new BravoException(
            ErrorCode.ModelConnectionFailed, "The connection to the Analysis Services engine failed.", exception);
    }

    /// <summary>
    /// Returns the data source as a URI if it is one, such as <c>powerbi://host/v1.0/myorg/workspace</c>. The
    /// server name of a local engine, such as <c>localhost:51000</c>, isn't.
    /// </summary>
    private static Uri? TryParseUri(string dataSource)
    {
        if (!dataSource.Contains("://", StringComparison.Ordinal) || !Uri.TryCreate(dataSource, UriKind.Absolute, out var uri))
        {
            return null;
        }

        return uri.Host.Length > 0 ? uri : null;
    }
}
