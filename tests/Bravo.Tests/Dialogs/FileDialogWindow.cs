using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls;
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
    private const int MessageTextId = 0xFFFF;
    private const int OpenButtonId = 1;
    private const int OpenFileNameBoxId = 1148;
    private const int SaveFileNameBoxId = 1001;

    private readonly HWND _dialog;

    private FileDialogWindow(HWND dialog)
    {
        _dialog = dialog;
    }

    public string FileName => GetText(FindFileNameBox());

    public string FileType => GetText(FindFileTypeBox());

    public nint Handle => _dialog;

    public string Title => GetText(_dialog);

    /// <summary>
    /// Waits until a window has a file dialog open.
    /// </summary>
    public static async Task<FileDialogWindow> WaitAsync(nint owner)
    {
        var dialog = new FileDialogWindow(await WaitForDialogAsync((HWND)owner));
        await Wait.UntilAsync(() => dialog.FileType.Length > 0);

        return dialog;
    }

    public Task CancelAsync()
    {
        return RepeatUntilHandledAsync(() => Click(CancelButtonId));
    }

    /// <summary>
    /// Types a path and clicks the button that opens or saves the file.
    /// </summary>
    public Task ConfirmAsync(string path)
    {
        return RepeatUntilHandledAsync(() =>
        {
            TypeFileName(path);
            Click(OpenButtonId);
        });
    }

    /// <summary>
    /// Chooses another file type.
    /// </summary>
    public void SelectFileType(int index)
    {
        var box = FindFileTypeBox();
        TestPInvoke.SendMessage(box, TestPInvoke.CB_SETCURSEL, (nuint)index, lParam: 0);
        // The box notifies the dialog only when the user makes the choice, so send the notification too.
        var notification = (nuint)(TestPInvoke.CBN_SELENDOK << 16);
        TestPInvoke.SendMessage(TestPInvoke.GetParent(box), TestPInvoke.WM_COMMAND, notification, (nint)box);
    }

    /// <summary>
    /// Waits until the dialog asks whether to replace a file, and answers.
    /// </summary>
    public async Task AnswerAsync(bool replace)
    {
        var button = (nuint)(replace ? MESSAGEBOX_RESULT.IDYES : MESSAGEBOX_RESULT.IDNO);
        var question = await WaitForDialogAsync(_dialog);
        // Windows asks with a task dialog and Bravo with a message box. Each ignores the message meant for the other.
        TestPInvoke.PostMessage(question, (uint)TASKDIALOG_MESSAGES.TDM_CLICK_BUTTON, button, lParam: 0);
        TestPInvoke.PostMessage(question, TestPInvoke.WM_COMMAND, button, lParam: 0);
        await Wait.UntilAsync(() => !TestPInvoke.IsWindow(question));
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

    private static List<HWND> FindChildren(HWND dialog, string className)
    {
        var children = new List<HWND>();
        TestPInvoke.EnumChildWindows(dialog, AddChild, lParam: 0);

        return children;

        BOOL AddChild(HWND window, LPARAM parameter)
        {
            if (GetClassName(window) == className)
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

    private static bool IsFileType(string text)
    {
        return text.Contains("(*.", StringComparison.Ordinal);
    }

    private HWND FindFileNameBox()
    {
        return FindChildren(_dialog, "Edit")
            .Single(box => TestPInvoke.GetDlgCtrlID(box) is OpenFileNameBoxId or SaveFileNameBoxId);
    }

    /// <summary>
    /// Finds the box with the file types by its text, because it has no ID in the save dialog.
    /// </summary>
    private HWND FindFileTypeBox()
    {
        return FindChildren(_dialog, "ComboBox").SingleOrDefault(box => IsFileType(GetText(box)));
    }

    /// <summary>
    /// Replaces the file name the way typing does. After the file type changes, the dialog ignores a name set any other
    /// way.
    /// </summary>
    private void TypeFileName(string name)
    {
        var box = FindFileNameBox();
        var text = Marshal.StringToHGlobalUni(name);
        TestPInvoke.SendMessage(box, TestPInvoke.EM_SETSEL, wParam: 0, lParam: -1);
        TestPInvoke.SendMessage(box, TestPInvoke.EM_REPLACESEL, wParam: 0, text);
        Marshal.FreeHGlobal(text);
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
