using System;
using System.IO;
using Bravo.Desktop.WebView;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// The folders of a WebView2 under test, separate for each test: the content folder, with a test page, and the
/// WebView2 user data folder.
/// </summary>
internal sealed class WebViewTestSite : IDisposable
{
    /// <summary>
    /// The prefix of the document title once the page has written its report. The report follows the prefix, as
    /// JSON.
    /// </summary>
    public const string ReportPrefix = "report:";

    // The page reports what it found when its first line ran, then what a document of another origin finds
    // and how the API responds. The page reports to its host through the document title, because the
    // application disables WebView2 web messages.
    private const string Page = """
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
            document.title = "report:" + JSON.stringify(report);
          });
        </script>
        </body>
        </html>
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "Bravo.Tests." + Guid.NewGuid().ToString("N"));

    /// <param name="withPage">Whether the content folder has the page.</param>
    public WebViewTestSite(bool withPage = true)
    {
        var contentFolder = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(contentFolder);
        if (withPage)
        {
            File.WriteAllText(Path.Combine(contentFolder, PageAddress.IndexFileName), Page);
        }

        Options = new WebViewOptions
        {
            UserDataFolder = Path.Combine(_root, "WebView2"),
            ContentFolder = contentFolder,
            AreDeveloperToolsEnabled = false,
        };
    }

    public WebViewOptions Options { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The WebView2 browser processes may still hold files of the user data folder open for a moment after
            // the controller is closed.
        }
    }
}
