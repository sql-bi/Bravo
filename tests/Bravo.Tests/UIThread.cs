using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Bravo.Tests;

internal static class UIThread
{
    /// <summary>
    /// Runs a test on a thread like the main thread of a Windows Forms application: a single-threaded apartment
    /// with a message loop. Controls need both, and xUnit runs tests on thread pool threads, which have neither.
    /// </summary>
    public static Task RunAsync(Func<Task> test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            // By default Windows Forms shows a dialog when an event handler throws, and the test run would wait for
            // someone to close it.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: true);
            var context = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(context);

            try
            {
                context.Post(_ => RunTest(), state: null);
                Application.Run();
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        return completion.Task;

        async void RunTest()
        {
            try
            {
                await test();
                completion.TrySetResult();
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
            finally
            {
                Application.ExitThread();
            }
        }
    }
}
