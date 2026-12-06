using System;
using System.IO;
using Bravo.Desktop.WebView;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// The directories of a WebView2 under test, which belong to one test: the directory of a test page that
/// stands in for the web UI, and the WebView2 user data folder.
/// </summary>
internal sealed class WebViewTestSite : IDisposable
{
    /// <summary>
    /// The document title prefix after the page has written its report. The report follows the prefix
    /// as JSON.
    /// </summary>
    public const string ReportPrefix = "report:";

    // The page reports what it finds when its first line runs, then what a document from another origin finds
    // and how the API responds. It reports to the test through the document title, because the application
    // disables WebView2 web messages.
    private const string Page = $$"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>loading</title></head>
        <body>
        <script>
          const report = {};
          const connection = window.bravoHost;
          report.connection = connection ? { address: connection.address, token: connection.token } : null;
          try { window.bravoHost = { address: "replaced", token: "replaced" }; } catch (error) { }
          try { window.bravoHost.token = "changed"; } catch (error) { }
          report.unchanged = !!connection && window.bravoHost === connection && connection.token === report.connection.token;

          report.loads = Number(sessionStorage.getItem("loads") || "0") + 1;
          sessionStorage.setItem("loads", String(report.loads));

          const otherOrigin = new Promise(resolve => window.addEventListener("message", event => resolve(event.data), { once: true }));
          const frame = document.createElement("iframe");
          frame.sandbox = "allow-scripts";
          frame.srcdoc = "<script>parent.postMessage(typeof window.bravoHost + ' in ' + window.location.origin, '*')<\/script>";
          document.body.appendChild(frame);

          const options = connection
            ? fetch(connection.address + "/options", { headers: { Authorization: "Bearer " + connection.token } })
                .then(response => "status " + response.status, error => "failed: " + error)
            : Promise.resolve("no connection");

          Promise.all([otherOrigin, options]).then(([otherOriginReport, optionsReport]) => {
            report.otherOrigin = otherOriginReport;
            report.options = optionsReport;
            document.title = "{{ReportPrefix}}" + JSON.stringify(report);
          });
        </script>
        </body>
        </html>
        """;

    private readonly TemporaryDirectory _root;

    /// <param name="hasHostPage">Whether the page exists.</param>
    /// <param name="waitForWebView2ToExit">
    /// <see langword="true"/> if the test closes WebView2 without waiting for its browser process to exit.
    /// </param>
    public WebViewTestSite(bool hasHostPage = true, bool waitForWebView2ToExit = false)
    {
        _root = new TemporaryDirectory { WaitForWebView2ToExit = waitForWebView2ToExit };
        var contentDirectory = _root.Combine("wwwroot");
        Directory.CreateDirectory(contentDirectory);
        HostPage = Path.Combine(contentDirectory, "index.html");
        UserDataFolder = _root.Combine("WebView2");
        if (hasHostPage)
        {
            File.WriteAllText(HostPage, Page);
        }
    }

    public string HostPage { get; }

    public string UserDataFolder { get; }

    /// <summary>
    /// Sets the options of a manager to the directories of this site, with the developer tools disabled as in a
    /// release build.
    /// </summary>
    public void Configure(WebViewOptions options)
    {
        options.HostPage = HostPage;
        options.UserDataFolder = UserDataFolder;
        options.AreDevToolsEnabled = false;
    }

    public void Dispose()
    {
        _root.Dispose();
    }
}
