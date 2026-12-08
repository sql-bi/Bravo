# Single instance and activation

One instance of Bravo runs for each user, Windows session, data directory, and elevation level. When the user
starts Bravo again, for example from the External Tools ribbon of Power BI Desktop while Bravo is open, the new
process redirects its activation to the running instance and exits. The running instance gives the activation
to the web UI, as it does the activation of its own start, and brings its main window to the foreground.

The design follows the app instancing API of the Windows App SDK: a process calls `FindOrRegisterForKey`, and if
another process has already registered the key, the process calls `RedirectActivationToAsync` on that instance
and exits
([Microsoft Learn](https://learn.microsoft.com/windows/apps/windows-app-sdk/applifecycle/applifecycle-instancing)).
Bravo implements the same members with a named mutex and a named pipe. Like the single-instance support of the
Visual Basic application model, the second process writes its arguments to the pipe and doesn't wait for a reply
([source](https://github.com/dotnet/winforms/blob/release/10.0/src/Microsoft.VisualBasic.Forms/src/Microsoft/VisualBasic/ApplicationServices/SingleInstanceHelpers.vb)).

## How it works

`Main` checks for a running instance right after it creates the environment, before anything reads or writes the
data directory:

1. `BravoApplication.GetAppInstanceKey(environment)` returns the key.
2. `AppInstance.FindOrRegisterForKey(key)` registers the process for the key, or finds the instance that has
   already registered it.
3. If the instance isn't the current one, `RedirectActivationToAsync` sends the activation arguments to it, and
   `Main` returns exit code 0. If the instance can't be reached, `Main` returns `ExitCode.ActivationNotDelivered`
   (1). In both cases the process shows nothing.
4. Otherwise `Main` passes the instance to `CreateBuilder`. It disposes the instance after the application, on the
   same thread, which unregisters the key.

| Type | Project | Description |
| --- | --- | --- |
| `AppInstance` | `Bravo.Platform.Windows` | Registers the key or finds the instance that registered it, redirects an activation, and raises `Activated` in the instance that receives it |
| `AppActivationArguments` | `Bravo.Core` | The activation arguments that the command line specifies. A redirection sends them as JSON |
| `IMainForm.BringToForeground` | `Bravo.Desktop` | Restores the main form if it's minimized and brings it to the foreground |

### Key and names

The key is the application ID and the first 8 bytes of a SHA-256 hash of the data directory, which is compared
without regard to case. Instances that use different data directories share no data, so they can run side by
side. A development build started with `--dev-data-folder` runs next to one that uses the default directory,
and a release build runs next to a development build because their application IDs differ.

`AppInstance` adds the user's security identifier to both names. The mutex, `<key>.<user SID>`, is created with
`NamedWaitHandleOptions.CurrentUserOnly` and `CurrentSessionOnly`, so it's in the namespace of the Windows
session and only the current user can open it. Pipe names are shared by all sessions, so the pipe name,
`<key>.<session ID>.<user SID>`, contains the session ID
([Microsoft Learn](https://learn.microsoft.com/windows/win32/termserv/kernel-object-namespaces)).

In an elevated process, both names end with `.Admin`. An elevated process and a process that isn't elevated
can't connect to each other's pipe: with `PipeOptions.CurrentUserOnly`, the client compares the owner of the pipe
with the owner of its own token, which for an elevated administrator is the Administrators group
([source](https://github.com/dotnet/runtime/blob/release/10.0/src/libraries/System.IO.Pipes/src/System/IO/Pipes/NamedPipeClientStream.Windows.cs)).
Each elevation level therefore has an instance of its own, and the two instances use the same settings file.

### The current instance

The process that acquires the mutex is the current instance. It creates the pipe at once, with a single server
instance so that the creation fails if another process created a pipe with that name, and listens from then
until it unregisters the key. It serves one client at a time:

- It reads the activation arguments, JSON in UTF-8 with camelCase names, until the client closes the pipe. It
  ignores data that isn't valid arguments, data larger than 1 MB, and a client that sends nothing for 2 seconds.
- It raises `Activated` for each redirection on a thread pool thread of its own, so that an exception thrown by a
  handler is unhandled, as on any other thread. A redirection that arrives before the first handler is added
  waits for it.
- If a client connects and closes the pipe before the instance waits for a connection, the pipe can't be used
  again, so the instance creates it again.

`BravoApplication.Run()` publishes the activation of its own start before the host starts, so the web UI gets
it first. It adds its `Activated` handler while the main form runs its message loop. The handler publishes the
activation as a host event and calls `IMainForm.BringToForeground()`. Before either one publishes an activation, it
adds the activation's server and database to `ActivatedServers`, because the web UI answers the event with a request
for that model ([model connections](model-connections.md)). If the policies can't be read, `Run()` unregisters the
key before it shows the message.

### Redirection

`RedirectActivationToAsync` connects to the pipe, waiting for it if it doesn't exist yet or another client is
using it, and writes the arguments. It has 5 seconds to connect and write, and it doesn't wait for a reply. It
returns `false` if it can't connect within that time or the pipe denies access.

### Foreground

Windows lets a process bring its window to the foreground only under the conditions that `SetForegroundWindow`
lists. The process that the user has just started meets them, and the running instance, which only receives a
message on a pipe, doesn't
([Microsoft Learn](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setforegroundwindow)). After
it connects, the redirecting process therefore gets the process ID of the instance with
`GetNamedPipeServerProcessId` and passes its right with `AllowSetForegroundWindow`
([Microsoft Learn](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-allowsetforegroundwindow)),
as the Windows App SDK does in `RedirectActivationToAsync`. The main form restores itself with `ShowWindow` and
`SW_RESTORE` if it's minimized, which keeps a maximized form maximized, and calls `Form.Activate`, which calls
`SetForegroundWindow`. If Windows still refuses, it flashes the taskbar button.

### What a second start does

| Running instance | Second start |
| --- | --- |
| Shows its main form | Redirects and exits with code 0. The instance publishes the activation and comes to the foreground |
| Is starting | Connects as soon as the pipe exists, which is right after the mutex is acquired. The instance raises `Activated` when `Run()` adds its handler, after the activation of its own start |
| Has closed its main form and is stopping | Redirects and exits with code 0. The instance raises no event, so nothing opens |
| Doesn't respond on its UI thread | Redirects and exits with code 0. The pipe is served on the thread pool, so the activation reaches the web UI, and the form comes to the foreground when its UI thread responds |
| Ended without unregistering the key, for example in a crash | Windows releases the mutex and closes the pipe, so the second start becomes the current instance |
| Runs at another elevation level, or for another user or session | Uses other names, so the second start becomes an instance of its own |
| Shows the message that the policies can't be read | Has unregistered the key, so the second start becomes the current instance and shows the same message |

## Rules

- Keep the instance check in `Main`, before the builder. A process that redirects its activation must not read or
  write the data directory, write a log, or send telemetry.
- Call `FindOrRegisterForKey`, `UnregisterKey`, and `Dispose` on the thread that runs `Main`. A mutex can be
  released only by the thread that owns it.
- Dispose the instance after the application, so that the key stays registered until the host has stopped and
  the log file is closed.
- Never rename or remove a property of `AppActivationArguments`. The instance that receives a redirection can be
  another version of the application.
- Keep an `Activated` handler short. Use a thread-safe member, such as `IMainForm.BringToForeground`, to reach the
  main form.

## Tests

The tests in `tests/Bravo.Platform.Windows.Tests/Activation` register a key of their own, a new GUID, so no test
reaches the instance of an application that a developer is running. `RegisteredAppInstance` registers the key on
a thread of its own and unregisters it on that thread, because a test with an `await` doesn't stay on one thread.
`TestHost` gives every builder whose test doesn't register a key one shared registered instance.

`BravoProcessTests` starts the real `Bravo.exe` twice with the data directory of the test, so the two processes
have a key that no developer's build has. In the test of a second start, the first process brings its window to
the foreground, so the window can take the focus from the developer for a moment. No other test brings a real
window to the foreground, and no test mixes elevation levels, which needs a UAC prompt.
