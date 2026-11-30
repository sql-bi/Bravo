# Architecture

What holds across the files of the system and no one file shows. Today this file covers the network: the
connections of the host and of the webview, their proxy and its credentials. The other parts of the system are
in [`design/`](design/README.md).

## Invariants

- No component builds an `HttpClient` or an `HttpMessageHandler` of its own: a component that calls a server
  takes its client from `IHttpClientFactory`. `AddNetwork`
  (`src/Bravo.Desktop/Network/NetworkServiceCollectionExtensions.cs`) gives every client of the factory the
  handler that has the proxy of the settings, the credentials for a proxy server and the error codes of
  `NetworkFailure`. A client built elsewhere has none of the three. No tool enforces it.
- A component whose `HttpClient` has a time-out reports the time-out itself, with `NetworkFailure.TimedOut`, as
  `HttpReleaseFeed` does. `HttpClient` ends such a request by cancelling it, and `NetworkFailureHandler` cannot
  tell that cancellation from one of the caller: the handler gives a time-out no code.
- No code checks the certificate of a server, or turns its check off. .NET checks it against the certificate
  stores of Windows, and the application has no list of certificates of its own. A certificate that Windows
  does not trust is the error `SecureConnectionFailed`. No tool enforces it.
- The page calls one server outside the machine, the endpoint of its telemetry. `WebViewProxy` computes the
  proxy of the webview for that one address, and gives the credentials of the user only to the proxy server on
  the way to it. A second server needs a change of `WebViewProxy` first.
- No test of the network under `tests/` reaches a server outside the machine, asks a name server for a name, or
  depends on the proxy that its machine has when the test starts. Its proxy is `TestProxy`, a proxy server on
  the loopback address that answers every request itself. The test names it in the settings of the
  application, or in the variable `HTTP_PROXY` of the executable that it starts. On a runner of GitHub Actions
  alone, `BravoSystemProxyTests` names it in the Internet settings of Windows, and puts back what it found. The
  addresses that a test asks for end in `bravo.test`, which only that proxy answers. `BravoExecutable` removes
  the proxy variables of the environment of the tests from every start.

## Guarantees toward the outside

- The credentials of the proxy server that a user entered in 1.0.x are found after the upgrade. They are one
  generic credential of the Windows Credential Manager, named `Bravo for Power BI/proxy`: the user name as
  text, `domain\user` for a user of a domain, and the password as its UTF-16 characters without a terminator.
  `WindowsProxyCredentialStoreTests` pins the form of the credential, on a runner of GitHub Actions only. No
  test pins its name.

## Choices

- One `ProxySelection` is made from the proxy settings when the host starts, and it is the only code that
  turns those settings into a proxy. It reaches the connections in three ways: the handler of every client of
  `IHttpClientFactory`; the default proxy of the process, `HttpClient.DefaultProxy`, for a client that the host
  does not create, such as the one of a library, which `DesktopHost.Run` and the reporter of a crash set before
  any request; the browser arguments of the webview (`WebViewProxy`). So the proxy does not change while the
  application runs: a change of the proxy options applies at the next start, as the options tell the user.
  Set aside: a proxy that changes while the application runs. It would replace the handlers under the requests
  in flight, and a library's own client, which takes the default proxy at its first request and keeps it, would
  not follow.

## Checked by hand

No test covers these, and a change of the network is checked on them by hand:

- A real proxy server of an enterprise, an auto-configuration script of an organization, and a network that
  inspects the connections with a certificate of its own.
- A proxy server that asks the webview for credentials with Digest, or with NTLM that the Windows user does not
  satisfy.
- The dialog box of Windows that asks for the credentials of the proxy server: no test shows it.
