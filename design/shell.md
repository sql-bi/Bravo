# Shell

The shell is the Electron application that owns the window. It starts the host, shows the page that
the host serves, and does for the page only what needs the window or the desktop.

## Placement

- The shell holds no application logic and never calls the internet. Everything else belongs in the
  host, so that the web UI keeps working in a plain browser.
- The shell and the host have no protocol of their own. The shell starts the host and reads its
  connection information; for anything else it calls the HTTP API, like the page.

## Host process

- The shell starts the host with `--stop-on-stdin-close true` and keeps that pipe open. It never
  tells the host to stop: the pipe closes when the shell exits, so a normal close and a kill end the
  host the same way.
- When the host doesn't start, doesn't report its address in time, or fails while the window is
  open, the shell shows an error and exits. It doesn't start the host again: a new host has a new
  port and a new token, so the page would lose its state anyway.
- When the host stops because something asked it to, such as Ctrl+C in a terminal that both
  processes share, the shell quits without an error.
- Only one function knows where the host's executable is.
- The shell never writes the token to a log, a command line, an environment variable or a URL.

## Window

- The window loads the host's address as it is, with no token in it. The page asks the shell for the
  token.
- Closing the window quits the application on every OS. Electron does this when nothing listens for
  `window-all-closed`, so the shell has no handler for it.
- The page's session is in memory. The host's port changes at every start and the page's origin with
  it, so nothing that the page stores could be read again.
- On Windows, Chromium's profile is in `%LOCALAPPDATA%\Bravo\Electron`. Electron's default is in the
  roaming profile, which is no place for a browser's cache. On other operating systems the profile
  is where Electron puts it.

## Functions for the page

- The page reaches the shell only through `window.bravoShell`, which the preload script exposes. The
  `BravoShell` interface is the complete list of its functions, and the web UI imports the same type.
- A function is added only if it needs the window or the desktop, and each one has a fallback for
  the browser in `web/shell.ts`. That module is the only place in the page that knows whether there
  is a shell.
- The preload script is a single file that imports nothing of ours but types, because a sandboxed
  preload script can't load other files.
- Each function calls the main process on a channel that has the function's name. The main process
  answers only the top frame of its window, and only while that frame shows the host's origin.

## Security

- Electron's defaults stay as they are: the sandbox, context isolation, no Node.js in the page and
  web security. No option of the window turns one of them off.
- The window loads the page over HTTP, not HTTPS, because the address is a loopback address and the
  traffic never leaves the machine.
- A permission is denied unless the page needs it, which today means the clipboard. Without a
  handler Electron grants whatever a page asks for.
- The window never leaves the host's origin and never opens another window.

## Tests

- The tests start the real shell with Playwright, and the shell starts the real host from the build
  output. They replace only the native error box, which Playwright can't dismiss.
- The shell has no code for the tests, except that it honors Chromium's `--user-data-dir` switch,
  which gives every test a profile of its own. A test finds the host among the child processes of
  the shell's main process.
