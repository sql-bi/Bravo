using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using Bravo.Core.Browser;

namespace Bravo.Platform.Windows.Tests.PowerBIService;

/// <summary>
/// Stands in for the system browser during a sign-in, without starting a process. For a sign-in page, it does what
/// the browser does once the user has signed in: it posts an authorization code to the redirect URI of the page,
/// where the sign-in library listens on the loopback address.
/// </summary>
internal sealed class TestSignInBrowser : IBrowserLauncher
{
    private readonly ConcurrentQueue<Uri> _signInPages = new();

    /// <summary>
    /// Gets the sign-in pages that were opened.
    /// </summary>
    public IReadOnlyList<Uri> SignInPages => [.. _signInPages];

    /// <summary>
    /// Gets or sets the exception that the next sign-in page throws instead of being opened.
    /// </summary>
    public Exception? NextPageException { get; set; }

    /// <summary>
    /// Gets or sets a value that indicates whether the user cancels the next sign-in page instead of signing in.
    /// </summary>
    public bool CancelNextPage { get; set; }

    public void Open(Uri uri)
    {
        throw new InvalidOperationException("A sign-in opens its page with OpenSignInPage, never with Open.");
    }

    public void OpenSignInPage(Uri uri, Uri authority)
    {
        // The same check as the launcher of the application.
        if (!EntraSignInSites.Contains(uri, authority))
        {
            throw new ArgumentException("The URL isn't a Microsoft Entra ID sign-in page.", nameof(uri));
        }

        _signInPages.Enqueue(uri);
        if (NextPageException is { } exception)
        {
            NextPageException = null;
            throw exception;
        }

        var query = HttpUtility.ParseQueryString(uri.Query);
        var redirectUri = query["redirect_uri"] ?? throw new InvalidOperationException("The sign-in page has no redirect URI.");
        var state = query["state"] ?? string.Empty;

        // The sign-in page requests response_mode=form_post, so Microsoft Entra ID returns a form that the browser
        // posts to the redirect URI.
        var form = CancelNextPage
            ? new Dictionary<string, string> { ["error"] = "access_denied", ["error_subcode"] = "cancel", ["state"] = state }
            : new Dictionary<string, string> { ["code"] = "test-authorization-code", ["state"] = state };
        CancelNextPage = false;

        _ = PostAsync(new Uri(redirectUri), form);
    }

    private static async Task PostAsync(Uri redirectUri, Dictionary<string, string> form)
    {
        // Bypass any proxy of the test machine, because the request goes to the loopback address. The library
        // starts listening only after OpenSignInPage returns, so retry until the listener accepts the connection.
        using var handler = new SocketsHttpHandler { UseProxy = false };
        using var client = new HttpClient(handler);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            try
            {
                using var content = new FormUrlEncodedContent(form);
                using var response = await client.PostAsync(redirectUri, content);

                return;
            }
            catch (HttpRequestException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }
        }
    }
}
