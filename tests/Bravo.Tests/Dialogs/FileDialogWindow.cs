using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bravo.Tests.Dialogs;

/// <summary>
/// Controls a native file dialog with window messages, because UI Automation needs the dialog to have the focus. Don't
/// use it on the UI thread, which has to handle the messages.
/// </summary>
internal sealed class FileDialogWindow
{
    private const string DialogClassName = "#32770";
    private const int CancelButtonId = 2;
    private const int FileNameBoxId = 1148;
    private const int FileTypeBoxId = 1136;
    private const int MessageTextId = 0xFFFF;
    private const int OpenButtonId = 1;

    private readonly HWND _dialog;

    private FileDialogWindow(HWND dialog)
    {
        _dialog = dialog;
    }

    public string FileTypes => FindChildren(_dialog, FileTypeBoxId, "ComboBox").Select(GetText).SingleOrDefault("");

    public nint Handle => _dialog;

    public string Title => GetText(_dialog);

    /// <summary>
    /// Waits until a window has a file dialog open.
    /// </summary>
    public static async Task<FileDialogWindow> WaitAsync(nint owner)
    {
        var dialog = new FileDialogWindow(await WaitForDialogAsync((HWND)owner));
        await Wait.UntilAsync(() => dialog.FileTypes.Length > 0);

        return dialog;
    }

    public Task CancelAsync()
    {
        return RepeatUntilHandledAsync(() => Click(CancelButtonId));
    }

    public Task OpenAsync(string path)
    {
        return RepeatUntilHandledAsync(() =>
        {
            // The combo box around the text box has the same ID.
            TestPInvoke.SetWindowText(FindChildren(_dialog, FileNameBoxId, "Edit").Single(), path);
            Click(OpenButtonId);
        });
    }

    /// <summary>
    /// Waits until the dialog shows a message, and closes the message.
    /// </summary>
    public async Task CloseMessageAsync()
    {
        var message = await WaitForDialogAsync(_dialog);
        TestPInvoke.PostMessage(message, TestPInvoke.WM_CLOSE, wParam: 0, lParam: 0);
        await Wait.UntilAsync(() => !TestPInvoke.IsWindow(message));
    }

    /// <summary>
    /// Waits until the dialog shows a message, and returns its text. This doesn't work for the messages of Windows.
    /// </summary>
    public async Task<string> ReadMessageAsync()
    {
        var message = await WaitForDialogAsync(_dialog);
        var text = "";
        await Wait.UntilAsync(() => (text = GetText(TestPInvoke.GetDlgItem(message, MessageTextId))).Length > 0);

        return text;
    }

    /// <summary>
    /// Returns the dialog that belongs to a window, or <see langword="null"/> if there's none.
    /// </summary>
    private static HWND? FindDialog(HWND owner)
    {
        HWND? dialog = null;
        TestPInvoke.EnumWindows(FindOwnedDialog, lParam: 0);

        return dialog;

        BOOL FindOwnedDialog(HWND window, LPARAM parameter)
        {
            var isOwned = TestPInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER) == owner;
            if (isOwned && TestPInvoke.IsWindowVisible(window) && GetClassName(window) == DialogClassName)
            {
                dialog = window;
            }

            return dialog is null;
        }
    }

    private static List<HWND> FindChildren(HWND dialog, int id, string className)
    {
        var children = new List<HWND>();
        TestPInvoke.EnumChildWindows(dialog, AddChild, lParam: 0);

        return children;

        BOOL AddChild(HWND window, LPARAM parameter)
        {
            if (TestPInvoke.GetDlgCtrlID(window) == id && GetClassName(window) == className)
            {
                children.Add(window);
            }

            return true;
        }
    }

    private static string GetClassName(HWND window)
    {
        Span<char> name = stackalloc char[256];

        return name[..TestPInvoke.GetClassName(window, name)].ToString();
    }

    private static string GetText(HWND window)
    {
        Span<char> text = stackalloc char[1024];

        return text[..TestPInvoke.GetWindowText(window, text)].ToString();
    }

    private static async Task<HWND> WaitForDialogAsync(HWND owner)
    {
        HWND? dialog = null;
        await Wait.UntilAsync(() => (dialog = FindDialog(owner)) is not null);

        return dialog!.Value;
    }

    private void Click(int buttonId)
    {
        TestPInvoke.PostMessage(_dialog, TestPInvoke.WM_COMMAND, (nuint)buttonId, lParam: 0);
    }

    /// <summary>
    /// Repeats an action until the dialog has closed or shows a message. A dialog that is still starting ignores the
    /// action, and there's no way to tell when it's ready.
    /// </summary>
    private Task RepeatUntilHandledAsync(Action action)
    {
        action();
        var stopwatch = Stopwatch.StartNew();

        return Wait.UntilAsync(() =>
        {
            var hasReacted = !TestPInvoke.IsWindow(_dialog) || FindDialog(_dialog) is not null;
            // Don't repeat it too soon, because the dialog can also be slow to react.
            if (!hasReacted && stopwatch.Elapsed > TimeSpan.FromSeconds(5))
            {
                action();
                stopwatch.Restart();
            }

            return hasReacted;
        });
    }
}
