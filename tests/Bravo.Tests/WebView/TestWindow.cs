using System.Drawing;
using System.Windows.Forms;
using Bravo.WebView;
using Microsoft.Web.WebView2.WinForms;

namespace Bravo.Tests.WebView;

internal sealed class TestWindow : Form
{
    public TestWindow(string userDataFolder)
    {
        ShowInTaskbar = false;
        Size = new Size(480, 360);

        WebView = new WebViewControl
        {
            Dock = DockStyle.Fill,
            CreationProperties = new CoreWebView2CreationProperties
            {
                UserDataFolder = userDataFolder,
            },
        };
        Controls.Add(WebView);
    }

    public WebViewControl WebView { get; }

    // The tests show their windows, because WebView2 raises no permission request in a window that isn't shown. This
    // keeps those windows from taking the focus from whoever is using the computer.
    protected override bool ShowWithoutActivation => true;
}
