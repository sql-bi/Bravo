using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.PowerBI.Service;

internal static class SignInDialogExtensions
{
    public const string Dialog = "#dialog-power-bi-signin";
    public const string SignInButton = $"{Dialog} .signin-do";

    /// <summary>
    /// Opens the sign-in dialog from the picture in the sidebar.
    /// </summary>
    public static async Task ShowSignInDialogAsync(this WebViewControl webView)
    {
        // A dialog that has just closed stays in the page while it fades out.
        await webView.WaitForRemovalAsync(Dialog);
        await webView.ClickAsync("#ctrl-user");
        await webView.WaitForElementAsync(Dialog);
    }

    public static async Task SignInAsync(this WebViewControl webView, string email)
    {
        await webView.ShowSignInDialogAsync();
        await webView.TypeEmailAsync(email);
        await webView.ClickSignInAsync();
        await webView.WaitForRemovalAsync(Dialog);
    }

    /// <summary>
    /// Waits until the page lets the user sign in, and clicks the button.
    /// </summary>
    public static async Task ClickSignInAsync(this WebViewControl webView)
    {
        await webView.WaitForSignInButtonAsync();
        await webView.ClickAsync(SignInButton);
    }

    public static Task TypeEmailAsync(this WebViewControl webView, string email)
    {
        return webView.ExecuteScriptAsync($$"""
            {
                const input = document.querySelector('{{Dialog}} .signin-email');
                input.value = {{JsonSerializer.Serialize(email)}};
                input.dispatchEvent(new Event('input'));
            }
            """);
    }

    /// <summary>
    /// Waits until the page lets the user sign in.
    /// </summary>
    public static Task WaitForSignInButtonAsync(this WebViewControl webView)
    {
        return webView.WaitForElementAsync($"{SignInButton}:not([disabled])");
    }

    public static Task WaitForTooltipOfAccountAsync(this WebViewControl webView, string tooltip)
    {
        return webView.WaitUntilAsync(
            $"document.querySelector('#ctrl-user').title === {JsonSerializer.Serialize(tooltip)}");
    }
}
