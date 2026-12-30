using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Bravo.Tests.Shared;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls;

namespace Bravo.Tests.Dialogs;

/// <summary>
/// Reads one of Bravo's task dialogs with UI Automation, because its texts and buttons aren't windows. Don't use it on
/// the UI thread, which has to answer.
/// </summary>
internal sealed class TaskDialogWindow(nint handle)
{
    private const string ButtonIdPrefix = "CommandButton_";

    private readonly HWND _dialog = (HWND)handle;
    private readonly AutomationElement _element = AutomationElement.FromHandle(handle);

    public nint Handle => _dialog;

    public string Heading => Find(AutomationElement.AutomationIdProperty, "MainInstruction").Current.Name;

    public string Text => Find(AutomationElement.AutomationIdProperty, "ContentText").Current.Name;

    /// <summary>
    /// Waits until Bravo shows a dialog that belongs to a window.
    /// </summary>
    public static async Task<TaskDialogWindow> WaitAsync(nint owner)
    {
        return new TaskDialogWindow(await FileDialogWindow.WaitForDialogAsync((HWND)owner));
    }

    /// <summary>
    /// Clicks a button, and waits until the dialog has closed.
    /// </summary>
    public Task ClickAsync(string buttonText)
    {
        var elementId = Find(AutomationElement.NameProperty, buttonText).Current.AutomationId;
        var buttonId = nuint.Parse(elementId.AsSpan(ButtonIdPrefix.Length), CultureInfo.InvariantCulture);
        // UI Automation can click too, but it never returns if the dialog doesn't have the focus.
        TestPInvoke.PostMessage(_dialog, (uint)TASKDIALOG_MESSAGES.TDM_CLICK_BUTTON, buttonId, lParam: 0);

        return Wait.UntilAsync(() => !TestPInvoke.IsWindow(_dialog));
    }

    private AutomationElement Find(AutomationProperty property, string value)
    {
        return _element
            .FindAll(TreeScope.Descendants, new PropertyCondition(property, value))
            .Cast<AutomationElement>()
            .First();
    }
}
