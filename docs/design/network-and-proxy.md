# Network and proxy

Every HTTP request that the host sends goes through the proxy that the user chose in the options dialog: the
system proxy, no proxy, or a proxy server that the user configured. This module provides that proxy, the
credentials for a proxy server that requires authentication, the message handler that every HTTP client uses,
and the error codes that tell the web UI why a request didn't reach its server.

The application is used on corporate networks, so it has to work there without any setup. The default is the
system proxy, including a proxy auto-configuration (PAC) script, and the host authenticates to a proxy server
as the current Windows user. The user is prompted for credentials only when a proxy server doesn't accept
that.

The design follows how .NET itself selects a proxy
([`SocketsHttpHandler`](https://learn.microsoft.com/dotnet/api/system.net.http.socketshttphandler),
[`HttpClient.DefaultProxy`](https://learn.microsoft.com/dotnet/api/system.net.http.httpclient.defaultproxy)),
the guidance for `IHttpClientFactory`
([Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/httpclient-factory)), and the credential
prompt and credential store of the NuGet client and Git Credential Manager.

## How it works

`BravoApplicationBuilder` calls `AddNetwork()`. `Run()` resolves `ApplicationProxy` right after it has read
the user settings and calls `ApplyToProcess` before the host starts.

| Type | Project | Description |
| --- | --- | --- |
| `ApplicationProxy` | `Bravo.Platform.Windows` | The proxy that the user settings specified at startup. Creates the message handler and sets the process defaults |
| `NetworkFailureHandler` | `Bravo.Platform.Windows` | The message handler that converts a request failure into a `BravoException` with an error code |
| `NetworkFailure` | `Bravo.Core` | Creates those exceptions |
| `ProxyCredentials` | `Bravo.Core` | The `ICredentials` that answers a proxy server's authentication challenge |
| `IProxyCredentialStore`, `WindowsProxyCredentialStore`, `WindowsProxyCredentialStoreOptions` | `Bravo.Core`, `Bravo.Platform.Windows` | The proxy credentials that the user stored in Windows Credential Manager |
| `IProxyCredentialPrompt`, `ProxyCredentialPrompt` | `Bravo.Core`, `Bravo.Desktop` | The Windows credential dialog |
| `ProxyCredentialProvider` | `Bravo.Core` | Prompts the user for the proxy credentials and stores them |
| `CredentialUserName` | `Bravo.Core` | Converts between a `NetworkCredential` and the single user name string that a user enters |
| `NetworkServiceCollectionExtensions` | `Bravo.Desktop` | `AddNetwork` |
| `NetworkEndpoints`, `ProxyCredentialsPromptResult` | `Bravo.Api` | `POST /network/proxy-credentials/prompt` and `DELETE /network/proxy-credentials` |

The proxy settings themselves, `ProxySettings` and `ProxyType`, belong to the
[settings and policies](settings-and-policies.md) module.

### Proxy

`ApplicationProxy.Create` turns the proxy settings into what .NET needs:

| `ProxyType` | Handler | Process default proxy |
| --- | --- | --- |
| `System` | `UseProxy` is `true` and `Proxy` is `null`, so the handler uses `HttpClient.DefaultProxy` | The object that .NET created, unchanged |
| `None` | `UseProxy` is `false` | An empty `WebProxy`, which every destination bypasses |
| `Custom` | A `WebProxy` with the address, the bypass-on-local setting, and the bypass list | A `WebProxy` with the same settings |

A custom proxy without an address is the same as no proxy. An address without a scheme gets the `http` scheme,
and the entries in the bypass list are regular expressions. The scheme is `http`, `https`, `socks4`,
`socks4a`, or `socks5`. .NET supports no other scheme for a proxy
([source](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpUtilities.SocketsHttpHandler.cs#L24)),
so the API and the settings file reject an address with any other. A user name and a password in the address
are left out of the proxy. .NET doesn't authenticate with them, and it puts the proxy address in an exception
message that the application logs.

The system proxy is the one that .NET creates for the process. .NET reads it from the `HTTP_PROXY`,
`HTTPS_PROXY`, `ALL_PROXY`, and `NO_PROXY` environment variables or, if they aren't set, from the user's
Windows proxy settings, including automatic detection and a PAC script. When a PAC script returns several
proxies and one doesn't respond, .NET tries the next one, but only if the handler's proxy is that system proxy
object
([source](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnectionPoolManager.cs#L390)).
For this reason `ApplicationProxy` doesn't implement `IWebProxy` and never wraps the system proxy in an object
of its own.

The proxy is created once, from the settings that the application has when it starts. A change to the proxy
type, the address, or the bypass settings takes effect the next time the application starts, as the options
dialog tells the user. A handler keeps the proxy that it has on its first request, and so does a client that
a library creates, so a proxy that changed while the application runs would reach only some of the
connections.

`GetProxy` returns the proxy server for a destination, and `IsSystemProxy` tells whether the application uses
the system proxy. They're for code that configures a network stack other than .NET's, such as
[WebView2](main-window.md#proxy).

### HTTP clients

Every HTTP client comes from `IHttpClientFactory`. `AddNetwork` calls `ConfigureHttpClientDefaults`, so every
client that the factory creates, including a client that a library registers, gets the same primary handler
from `ApplicationProxy.CreateHandler`. It's a `NetworkFailureHandler` around a `SocketsHttpHandler` with these
settings:

- The proxy, as described above, and `ProxyCredentials` as its `DefaultProxyCredentials`.
- A `PooledConnectionLifetime` of two minutes, so that a client that lives as long as the application picks
  up DNS changes
  ([Microsoft Learn](https://learn.microsoft.com/dotnet/fundamentals/networking/http/httpclient-guidelines#dns-behavior)).
  For the same reason the factory never replaces the handler: `AddNetwork` sets the handler lifetime to
  infinite
  ([Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/httpclient-factory#using-ihttpclientfactory-together-with-socketshttphandler)).
- No `ActivityHeadersPropagator`, so that a request doesn't carry a `traceparent` header. The trace ID of the
  application stays in its [log](logging.md) and isn't sent to a server or to a proxy on the way.

### Process defaults

A library that creates its own `HttpClient`, such as the Analysis Services client library
([model connections](model-connections.md)), gets none of this. It uses `HttpClient.DefaultProxy`, which a
handler reads on its first request, and `DistributedContextPropagator.Current`, which a handler reads when
it's created. `ApplicationProxy.ApplyToProcess` therefore sets both before the host starts:

- The default proxy becomes the one in the table above. For the system proxy, the object stays the one that
  .NET created, and `ProxyCredentials` becomes its credentials. The object already has credentials when an
  environment variable specifies a proxy with a user name and a password. They answer only for that proxy, so
  they're asked first, and `ProxyCredentials` answers for any other proxy.
- The propagator becomes one that writes no header.

A handler keeps the propagator that it finds when it's created, so a client that a library creates earlier,
or keeps in a static field, would still write the header. The application project therefore also sets the
`HttpActivityPropagationSupport` property to `false`
([Microsoft Learn](https://learn.microsoft.com/dotnet/core/deploying/trimming/trimming-options#trim-framework-library-features)).
The .NET SDK writes it to `Bravo.runtimeconfig.json` as `System.Net.Http.EnableActivityPropagation`
([Microsoft Learn](https://learn.microsoft.com/dotnet/core/runtime-config/networking#http-activity-propagation)),
and with it no `HttpClient` in the process starts an activity for a request or adds the headers.

In `Bravo.exe`, that setting is what keeps the headers off every request. The handler setting and the
process default propagator do the same in a process that doesn't have it, such as a test process, where the
tests cover them.

### Proxy credentials

.NET calls `ProxyCredentials.GetCredential` each time a proxy server responds with an authentication
challenge, once for each scheme that the proxy server offers:

1. If the `UseDefaultCredentials` setting is `false` and the user stored credentials, they're returned for any
   scheme.
2. Otherwise, the credentials of the current Windows user are returned for Negotiate and NTLM, which never
   send a password. For Basic and Digest, nothing is returned, and the request fails with the
   `ProxyAuthenticationRequired` error code.

Because the credentials are requested for every challenge, a change to the setting or to the stored
credentials takes effect immediately, without a restart. No setting has to allow the Windows credentials.
Chromium, the browser engine of WebView2, also uses them for a proxy by default
([Chromium](https://www.chromium.org/developers/design-documents/http-authentication/)). Any proxy server that
a connection goes through can therefore request the user's Windows identity.

`WindowsProxyCredentialStore` keeps the stored credentials in Windows Credential Manager. Every released
version reads and writes the same credential, so its format never changes:

- **Credential.** One generic credential (`CRED_TYPE_GENERIC`) with local machine persistence.
- **Target name.** `Bravo for Power BI/proxy`. A development build uses
  `Bravo for Power BI (development)/proxy`, so it never reads or replaces the credentials of the installed
  application.
- **User name.** One string. `CredentialUserName` joins a domain and a user name as `DOMAIN\user`, and it
  leaves any other name, such as `user@contoso.com`, unchanged.
- **Password.** The UTF-16 characters of the password, without a null terminator.

If the credential can't be read, the store logs a warning and returns no credentials, because it's read while
a request is in progress. It's read for every challenge, so a failure that repeats is logged once. If the
credential can't be saved or deleted, the store throws a `BravoException` with the
`ProxyCredentialsStoreFailed` code.

`POST /network/proxy-credentials/prompt` calls `ProxyCredentialProvider.GetAsync`, which shows the prompt with
the stored user name and stores the credentials that the user enters. The prompt is the Windows credential
dialog (`CredUIPromptForWindowsCredentials`). `ProxyCredentialPrompt` gets the window handle of the main form
from `MainFormDispatcher`, so that the form owns the dialog, and it shows the dialog on a background thread of
its own. The dialog blocks the thread that shows it until the user closes it, and the UI thread has to keep
processing messages so that the main form can still close, for example when an installer asks the application
to exit.

Only one dialog is open at a time. A request that arrives while the dialog is open gets that dialog's result.
The dialog can't be closed from code, so aborting the request doesn't close it, and the credentials that the
user then enters are still stored.

The response has `entered` set to `false`, and the stored credentials are unchanged, if the user cancels the
dialog, enters no user name, or the application has no main form. `DELETE /network/proxy-credentials` deletes
the stored credentials.

### Network error codes

`NetworkFailureHandler` converts the failure of a request that didn't reach its server into a
`BravoException`, so every client reports the same causes with the same codes:

| Error code | Cause |
| --- | --- |
| `ProxyAuthenticationRequired` | A proxy server responded with status 407. .NET throws for an `https` destination and returns the response for an `http` destination, and the handler converts both |
| `ProxyConnectionRefused` | A proxy server refused to connect to the destination |
| `ServerUnreachable` | The name of the server couldn't be resolved, the connection failed, or the server didn't respond in time. .NET reports an unreachable proxy server in the same way |
| `SecureConnectionFailed` | The TLS handshake failed, for example because Windows doesn't trust the server certificate |

Any other `HttpRequestException` passes through unchanged, a response with a non-success status code is
returned to the caller, and a request that the caller cancels isn't a failure. The message of the exception
names only the host of the destination, because the API sends it to the web UI. After a redirect, that's the
host that the request was redirected to.

The inner exception is the one that .NET threw, and the application logs it. For a tunnel that a proxy server
refuses, its message contains the proxy address. `NetworkFailure` removes a user name and a password from that
address, which an environment variable can specify with them.

The handler can't report a timeout. `HttpClient` enforces its `Timeout` by canceling the request, and a
handler can't tell that from a cancellation by the caller. The code that owns the client can, and it throws
the exception that `NetworkFailure.CreateTimeout` creates.

## Rules

- Get every HTTP client from `IHttpClientFactory`. Don't create an `HttpClient` or an `HttpMessageHandler`,
  and don't call `ConfigurePrimaryHttpMessageHandler` for a client, because that replaces the handler with
  the proxy, the credentials, and the error codes.
- Don't implement `IWebProxy`, and don't wrap `HttpClient.DefaultProxy`. For the system proxy, give a handler
  no proxy object.
- Don't change the proxy while the application is running, and don't read the proxy settings again to create
  another `ApplicationProxy`.
- Call `ApplyToProcess` before the host starts and before any code creates an HTTP client. A process of the
  application that sends requests without running the host must call it too.
- Never send a `traceparent` header or another trace context header on an outgoing request. Don't remove
  `HttpActivityPropagationSupport` from the application project, and don't add a library that writes the
  headers itself, as the Azure SDK client libraries do.
- Offer the Windows credentials only for Negotiate and NTLM. Never send a password that the user didn't
  store.
- Never change the target name, the type, or the format of the stored credential.
- Never log credentials or a proxy address, which can contain a password. Don't put more than the destination
  host in the message of a network error.
- Don't validate a server certificate in code, and don't turn validation off. .NET validates it against the
  Windows certificate stores.
- If you set `HttpClient.Timeout`, report the timeout with `NetworkFailure.CreateTimeout`.
- Show the credential dialog on a thread of its own, never on the UI thread, with the window handle from
  `MainFormDispatcher` as its owner. A service never resolves `IMainForm`.

## Tests

No network test reaches a server outside the machine, resolves a name through DNS, or depends on the proxy of
the machine it runs on. The proxy of a test is `TestProxy`, which listens on the loopback address, responds to
every request itself, and records the requests it receives. A destination with a `bravo.test` host name is
only ever sent to a handler that has the test proxy.

- `ApplicationProxyTests` and `NetworkFailureHandlerTests` cover the handler, the error codes, and the
  authentication schemes. They pass a `WebProxy` of their own where the application uses the system proxy, so
  they never read `HttpClient.DefaultProxy`.
- `BravoApplicationNetworkTests` builds the application with a custom proxy in the settings file and sends
  through the clients of its `IHttpClientFactory`.
- `BravoApplicationRunNetworkTests` runs the application and sends a request from a hosted service, as a
  library would. Their destination is a loopback address that no connection can reach, so a request that
  misses the test proxy fails on the machine.
- Running the application sets the process defaults. Every test class that calls `Run()` or `ApplyToProcess` is
  therefore in the `ProcessNetworkDefaults` collection of its project, which runs while no other test of the project
  runs, and a `ProcessNetworkDefaultsScope` restores the defaults after each test. Don't call either method in a test
  outside that collection. `TabularConnectionFactoryProxyTests` calls `ApplyToProcess`, so it's in the collection of
  `tests/Bravo.Platform.Windows.Tests`.
- `TestHost` replaces the credential store with a substitute, so a test that builds the application never
  reads or writes Windows Credential Manager, whatever its settings are.
- `WindowsProxyCredentialStoreTests` reads and writes Windows Credential Manager, so it runs only on a GitHub
  Actions runner. `CreateBuilder_ReleaseBuild_StoresTheProxyCredentialsUnderTheReleasedTargetName` fails if
  the target name changes. `WindowsProxyCredentialStoreReadTests` runs everywhere. A test function stands in
  for reading Windows Credential Manager, which can't be made to fail.
- `ProxyCredentialPromptTests` covers what the prompt does around the credential dialog, with a test function
  in place of the dialog, and it packs and unpacks the dialog's buffers in memory. No test can show the
  dialog, because it can't be driven from another process. Check it by hand when you change
  `ProxyCredentialPrompt`.
- `TestApi` registers substitutes for the prompt and the store, so the route tests show no dialog and don't
  touch Windows Credential Manager.

`RuntimeConfigurationTests` reads `Bravo.runtimeconfig.json` and fails if HTTP activity propagation isn't
disabled there.

`BravoProcessNetworkTests` starts `Bravo.exe`, because a test can't set the system proxy of .NET for an
application in its own process. The tests read the [update feed](updates.md) through the `HTTP_PROXY`
environment variable of the process, through the user's proxy settings in Windows, and through a PAC script
whose first proxy doesn't respond, which proves the failover. One test authenticates with credentials stored
in Windows Credential Manager. The tests that change the Windows proxy settings or Windows Credential Manager
run only on a GitHub Actions runner and restore or delete what they changed. No test changes the proxy
settings of a developer machine.
