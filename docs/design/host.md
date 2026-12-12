# Host

`Bravo.Host` is the running application: the web server, the web UI and the HTTP API. The executable and the
tests build it with `BravoApplication.CreateBuilder` and run it in their own process, so they run the same
application.

## Composition

- The builder registers the services, and the application owns the request pipeline and the routes. Neither
  holds the logic of a topic: they only call the topic's `AddXxx`, `UseXxx` or `MapXxx` extension methods, or
  register its `XxxOptionsSetup` class, as ASP.NET Core does for the options of one of its components.
- The endpoints of a resource or a feature live in a static class named after it with an `Api` suffix, whose
  `MapXxxApi` method maps them, as `ApplicationApi` does for `/api/application`.

## Configuration

- The code that creates the application configures it with `BravoApplicationOptions`, and nothing else does.
  The host reads no settings files, no environment variables and no command-line arguments. A variable such as
  `ASPNETCORE_ENVIRONMENT`, set on the machine for other applications, can't change how Bravo runs, and no
  argument given to the executable can turn on what exists only for development.

## Web UI files

- The build of `Bravo.Host` copies the web UI, as `npm run build` last left it, into the output of every
  project that references `Bravo.Host`.
- `WebRootPaths` serves the web UI from other folders in place of that copy. Pointed at the folders that
  `npm run build` writes to, it shows a new build of the web UI at the next reload, without a .NET build.
- The host sends the web UI files with a content security policy that lets the page load and call only the
  host. The browser then keeps the page from calling the internet, in the window and in a browser alike.

## Tests

- Every test calls the HTTP API of a running host, the way the page does. No test creates a class of the host
  on its own.
- The test project mirrors the host: a test class is named after the type it tests, with a `Tests` suffix,
  and sits in the same folder.
- A behavior that comes from the pipeline and not from one of our types, such as the allowed host names, is
  tested with the application.
- Routes that only the tests need are mapped outside `/api`, so that a test can call them with or without the
  token.
