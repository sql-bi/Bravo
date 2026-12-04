using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using Bravo.Core.Browser;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service.Entra;

/// <summary>
/// Stands in for the system browser during a sign-in, without starting a process. When asked to open a sign-in
/// page, it does what the browser does once the user has signed in: it posts an authorization code to the page's
/// redirect URI, where MSAL listens on the loopback address.
/// </summary>
internal sealed class FakeSignInBrowser : IBrowserLauncher
{
    /// <summary>
    /// The sign-in pages that it was asked to open.
    /// </summary>
    public List<Uri> OpenedSignInPages { get; } = [];

    public void Open(Uri address)
    {
        throw new InvalidOperationException("A sign-in must open its page with OpenSignInPage, not with Open.");
    }

    public void OpenSignInPage(Uri address, Uri authority)
    {
        OpenedSignInPages.Add(address);

        var query = HttpUtility.ParseQueryString(address.Query);
        var redirectUri = query["redirect_uri"] ?? throw new InvalidOperationException("The sign-in page has no redirect URI.");

        _ = PostAuthorizationCodeAsync(new Uri(redirectUri), query["state"] ?? string.Empty);
    }

    private static async Task PostAuthorizationCodeAsync(Uri redirectUri, string state)
    {
        // The sign-in page requests response_mode=form_post: Microsoft Entra ID returns a form that the browser
        // posts to the redirect URI.
        var form = new Dictionary<string, string> { ["code"] = "test-authorization-code", ["state"] = state };

        // Bypass any proxy of the test machine: the request goes straight to the loopback address. MSAL starts
        // listening only after OpenSignInPage returns, so retry until the listener accepts the connection.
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
