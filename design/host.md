# Host

The host is the .NET process that does the work: it serves the web UI and the HTTP API. It runs on its
own, so the web UI works in a plain browser with nothing else running.

## Configuration

- The command line is the only configuration. The host reads no settings files and no environment
  variables, so nothing else on the machine can change how it listens.

## Project layout

- The project is organized by topic. Each topic has one folder, named after what it is in the product
  or in ASP.NET Core, and that folder holds everything for the topic: endpoints, services, contracts,
  options and the methods that register them.
- Related topics share a parent folder: `PowerBI/Desktop` and `PowerBI/Service`, not `PowerBIDesktop`
  and `PowerBIService`.
- `Program.cs` is the only file at the project root. It creates the application builder, builds the
  application and runs it, and nothing else.
- The builder registers the services, and the application owns the request pipeline and the routes.
  Neither holds the logic of a topic: a topic exposes its own `AddXxx`, `UseXxx` or `MapXxx` extension
  methods, and they only call them.
- There are no catch-all folders such as `Helpers`, `Utils`, `Common`, `Models` or `Services`.
- Each type has its own file, and its namespace matches its folder.

## Tests

- Every test calls the HTTP API of a running host, the way the page does. No test creates a class of
  the host on its own.
- The test project mirrors the host: a test class is named after the type it tests, with a `Tests`
  suffix, and sits in the same folder.
- A behavior that comes from the pipeline and not from one of our types, such as the allowed host
  names, is tested with the application.
- What the host does as a process, such as stopping when standard input closes, is tested on the
  built executable, started as a child process the way the shell starts it.

## Connection information

- Once it is listening, the host writes one line of JSON to standard output, with its address and the
  API token. This is how the process that started the host learns where to connect.
- Standard output carries nothing else. Logs go to standard error.

## Parent process

- With `--stop-on-stdin-close true` the host stops when its standard input closes. The process that
  started it holds the other end of that pipe for as long as it runs, so the host also stops when
  that process is killed.
- Without the option the host never reads standard input. A terminal, a test runner or a CI job can
  hand it an input that is already closed, and the host must keep running on its own.
- With the option the host doesn't log its address with the token. The parent process already has
  both from the connection information, and it may keep the host's log.

## Page startup

- The page never gets the token from the host over HTTP: a route that hands out the token would hand
  it to any caller. In a browser the token is in the URL fragment (`#token=<token>`), which browsers
  don't send to the server. In the shell the page asks the shell for it.
- Everything else the page needs to start comes from `GET /api/bootstrap`.
- The port changes at every start, and the page's origin changes with it. State that must survive a
  restart belongs in the host, not in `localStorage`.
- The page never calls the internet. Anything that needs the network goes through the host.

## Web UI files

- The web UI is built separately with npm. The host's build only copies the result to a `wwwroot`
  folder next to the executable.
- The host finds that folder relative to its executable, not to the working directory, so it behaves
  the same from the build output and from a published folder.
- The host sends the web UI files with a content security policy that lets the page load and call
  only the host. The browser then enforces that the page never calls the internet, in the shell and
  in a plain browser alike.
