# Power BI service

The host signs the user in to the Power BI service and lists the semantic models that the account can access.
It finds the cloud environments of an account, signs the account in to Microsoft Entra ID with the Microsoft
Authentication Library (MSAL), keeps the profile of the signed-in account while the application runs, and reads
the account picture. The connection to a semantic model belongs to the [model connections](model-connections.md)
module.

The names follow the Power BI cmdlets for PowerShell, whose profile and environment types describe the same
things ([source](https://github.com/microsoft/powerbi-powershell/tree/master/src/Common/Common.Abstractions)),
and `SignInManager<TUser>` of ASP.NET Core Identity, which signs users in and out.

## How it works

`BravoApplicationBuilder` calls `AddPowerBIService()`. The routes are under `/power-bi/service`:

| Route | Calls |
| --- | --- |
| `POST /power-bi/service/environments/discover` | `IPowerBIGlobalServiceClient.DiscoverEnvironmentsAsync` |
| `POST /power-bi/service/account/sign-in` | `PowerBISignInManager.SignInAsync` |
| `POST /power-bi/service/account/sign-in-silently` | `PowerBISignInManager.SignInSilentlyAsync` |
| `POST /power-bi/service/account/sign-out` | `PowerBISignInManager.SignOutAsync` |
| `GET /power-bi/service/account/picture` | `IPowerBIGlobalServiceClient.GetAccountPictureAsync` |
| `GET /power-bi/service/semantic-models` | `ISemanticModelSource.GetSemanticModelsAsync` |

The web UI asks for the environments of an email address, and then signs in with the email address and the name
of an environment. At startup it silently signs in the account that it remembers, and it shows its sign-in dialog
only when the user asks to sign in or a route returns `SignInRequired`.

| Type | Project | Description |
| --- | --- | --- |
| `PowerBISignInManager` | `Bravo.Core` | Signs accounts in and out, and holds the profile of the signed-in account |
| `PowerBIProfile`, `PowerBIEnvironment`, `SignedInAccount` | `Bravo.Core` | The signed-in account, its environment, and the cluster of its tenant |
| `IPowerBICredential`, `PowerBIAccessToken` | `Bravo.Core` | Provides the access tokens of the signed-in account |
| `IEntraSignInClient`, `SignInMethod` | `Bravo.Core` | Signs an account in to Microsoft Entra ID |
| `IPowerBIGlobalServiceClient` | `Bravo.Core` | Discovers the environments, finds the cluster of a tenant, and reads the account picture |
| `ISemanticModelSource`, `SemanticModel`, `SemanticModelAccess`, `SemanticModelEndorsement`, `SemanticModelConnectionMode` | `Bravo.Core` | The semantic models that the account can access |
| `MsalSignInClient` | `Bravo.Platform.Windows` | Signs accounts in with MSAL, through the Windows broker or the system browser |
| `PowerBIGlobalServiceClient`, `SemanticModelSource` | `Bravo.Platform.Windows` | Send the requests to the Power BI service |
| `PowerBIServiceServiceCollectionExtensions` | `Bravo.Desktop` | `AddPowerBIService` |
| `PowerBIServiceEndpoints` and the request and response types | `Bravo.Api` | The six routes |

### Environments

An account belongs to a Power BI cloud, such as the commercial cloud, a US Government cloud, or the cloud that
21Vianet operates in China. Each cloud has its own Microsoft Entra ID authority and Power BI service
([Microsoft Learn](https://learn.microsoft.com/power-bi/developer/embedded/embed-sample-for-customers-national-clouds)).
`PowerBIGlobalServiceClient.DiscoverEnvironmentsAsync` asks the global endpoint of the Power BI service which
clouds an email address belongs to:

- It sends `POST powerbi/globalservice/v202408/environments/discover?user=<email>` without a token, and
  `v202003` if the newer version returns 404. If every version returns 404, the service doesn't know the
  account, and the list is empty.
- The global endpoint is `https://api.powerbi.com/` unless the computer configures the `PowerBIDiscoveryUrl`
  registry value, which Microsoft documents for Power BI Desktop in a US Government cloud
  ([white paper](https://github.com/microsoft/Federal-Business-Applications/tree/main/whitepapers/power-bi-registry-settings)).
  The client reads it from `HKEY_LOCAL_MACHINE` at every discovery: first from
  `SOFTWARE\Policies\Microsoft\Microsoft Power BI`, then from `SOFTWARE\Microsoft\Microsoft Power BI`, each in
  the 64-bit and the 32-bit registry view. Only a string value that isn't empty counts. A value that isn't an
  `https` address, or a key that can't be read, is the `ServiceRequestFailed` error, and the client never falls back
  to the commercial cloud.
- For each cloud of the response, the authority is the endpoint of the `aad` service, the service address and the
  resource of the access tokens are those of the `powerbi-backend` service, and the client ID is the one of the
  `powerbi-desktop` application. The client signs in with the application registration of Power BI Desktop, which
  needs no admin consent in each tenant. A cloud that lacks any of these, or whose authority or
  service address isn't an `https` address, is skipped, and so are the clouds in which Microsoft develops the
  service.

The web UI receives only the name and the description of each environment. A sign-in request names an
environment, and the sign-in discovers the environments again and uses the one with that name. The authority,
the client ID, and every address that receives an access token therefore come from the Power BI service, never
from a request.

After the sign-in, `GetClusterAddressAsync` sends
`PUT spglobalservice/GetOrInsertClusterUrisByTenantlocation` to the service address with the access token and an
empty JSON body. The response names the cluster that serves the tenant, which must be an `https` address. Status
401 or 403 is the `ServiceRequestFailed` error, not `SignInRequired`, because an account without a Power BI license
gets them too and would be asked to sign in again and again.

### Sign-in

`PowerBISignInManager.SignInAsync` discovers the environments, calls `IEntraSignInClient.SignInAsync`, gets an
access token from the credential, finds the cluster, and then makes the new profile current. It's the only method
that shows a sign-in window.

The sign-in method is the Windows broker (Web Account Manager), unless the `UseSystemBrowserForAuthentication`
policy, or the option of the same name when no policy is configured, selects the system browser. The policy wins
in both directions. The application never uses an embedded browser.

`MsalSignInClient` first tries to sign the account in without a window, with the tokens that an earlier sign-in
cached: with the broker and then with the system browser, or with the system browser only. An account that last
signed in through the system browser on a computer where the broker fails still signs in without a window. If no
method succeeds, the client shows a window:

- **Broker.** The window of the broker needs an owner, so that it doesn't open behind the application
  ([Microsoft Learn](https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/desktop-mobile/wam)).
  The client gets the handle of the main form from `MainFormDispatcher`, which reads it on the UI thread. Without
  a main form, the client uses the system browser. MSAL itself uses the system browser where the broker can't be
  used, such as on a Windows version without it.
- **System browser.** MSAL listens on `http://localhost` and a port that it chooses, and the page posts the result
  to it (`response_mode=form_post`). The client opens the page with `IBrowserLauncher.OpenSignInPage`, which
  accepts only an `https` page on the host of the authority or on the sign-in host of a Microsoft cloud
  ([Microsoft Learn](https://learn.microsoft.com/entra/identity-platform/authentication-national-cloud#microsoft-entra-authentication-endpoints)).
  No route calls that method, and these hosts aren't trusted sites ([main window](main-window.md#browser-launcher)).

The window suggests the email address of the request, lets the user choose any account (`prompt=select_account`),
and offers only work or school accounts (`msafed=0`). A claims challenge from the attempt without a window, such as
a policy of the organization that requires multifactor authentication, goes to the window
([Microsoft Learn](https://learn.microsoft.com/entra/identity-platform/claims-challenge)).

If the broker fails, the sign-in continues once in the system browser, within the same request. It doesn't
continue when the user closed the window, when Microsoft Entra ID responded with an error number (such as
`AADSTS53003`), or when a request didn't reach Microsoft Entra ID, because the system browser would end the same
way. MSAL reports a broker without a network as a retryable error
([source](https://github.com/AzureAD/microsoft-authentication-library-for-dotnet/blob/main/src/client/Microsoft.Identity.Client.Broker/WamAdapters.cs)),
as it does a server error of Microsoft Entra ID, and a retryable error is the `ServerUnreachable` error wherever it
occurs, also when a token is renewed. MSAL documents the error numbers for diagnostics only, and it reports them for
its own requests only, so for an error of the broker the client looks for the number in the message, which it never
logs. A failure without a number continues in the system browser, which costs at most a second window that ends
with the same error.

The call to MSAL runs on the thread of the request, never on the UI thread, and it doesn't block a thread while the
window is open. MSAL can't tell that the user closed the system browser, so Microsoft recommends a timeout of a few
minutes ([Microsoft Learn](https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/using-web-browsers)).
After five minutes, or when the request is aborted, the manager stops waiting, and the sign-in ends with the
`SignInTimedOut` error or the cancellation. MSAL might still wait for the window, so the sign-in goes on until MSAL
returns, and it then leaves the profile unchanged, because the web UI was told that nothing changed. Its tokens
stay in the cache, so the next sign-in doesn't need a window. A lock orders the two: a sign-in that made its profile
current just before the request stopped waiting returns that profile.

One sign-in, silent sign-in, or sign-out runs at a time, including a sign-in whose request stopped waiting.
Another one fails at once with `SignInInProgress`. It doesn't wait, because a sign-in lasts as long as its window
stays open, and a request that waited would open a second window as soon as the first one closed.

If the user closes the window, the response has no account, and that isn't an error. If a sign-in fails, the
previous profile stays.

### Token cache

MSAL keeps the tokens and the accounts in `entra-token-cache.bin` in the data directory, a file that Windows
encrypts for the user with the Data Protection API
([Microsoft Learn](https://learn.microsoft.com/entra/msal/dotnet/how-to/token-cache-serialization)).
The client opens it at the first sign-in and checks that it can write and read it. If it can't, for example because
the directory can't be created or another process keeps the lock file locked, the client logs a warning and keeps
the tokens in memory, so the accounts must sign in again at the next start. It never saves the tokens without
encryption.

The client creates one MSAL client for each client ID, authority, and use of the broker, and keeps it for the life
of the process, as MSAL recommends. MSAL sends its own requests through the HTTP client that `AddPowerBIService`
creates with `IHttpClientFactory`, so they use the proxy that the user chose and get the network error codes
([network and proxy](network-and-proxy.md)). The broker and the system browser send their own requests.

`SignOutAsync` ends the profile first, so that the application is signed out even if the cache can't be updated,
and then removes every account of the cache through the client without the broker. When the broker is the sign-in
method, or was the method when the account signed in, it first removes them through the client with the broker,
which also signs each account out of the broker for this application.

### Profile and access tokens

`PowerBIProfile` holds the account, its environment, the cluster of its tenant, and its credential. It lasts until
the next sign-in, the sign-out, or the end of the process. `GetRequiredProfile` throws `SignInRequired` when no
account is signed in.

`IPowerBICredential.GetAccessTokenAsync` returns a token for the scope `<resource>/.default`, with the time when it
expires. MSAL returns the cached token or renews it without user interaction
([Microsoft Learn](https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/acquire-token-silently)).
`RefreshAccessTokenAsync` ignores the cached token and gets a new one with the refresh token, which the Analysis
Services client library needs shortly before the token of an open connection expires
([model connections](model-connections.md)). No member of the credential shows a window. When a token can't be
renewed without one, the credential throws `SignInRequired`, and the web UI shows its sign-in dialog.

### Semantic models

`SemanticModelSource.GetSemanticModelsAsync` sends two requests to the cluster of the tenant, at the same time and
with the access token: `GET powerbi/databases/v201606/workspaces` lists the workspaces of the account, and
`GET metadata/v201901/gallery/sharedDatasets` lists the models that the account can access, each with its
workspace. They aren't part of the documented Power BI REST API, which needs an application registration of its
own, so `ISemanticModelSource` keeps them replaceable.

- A model joins its workspace by the workspace ID. The personal workspace has an ID in the first list and the ID of
  the user in the second, so it joins by its type: a workspace of type `User` without a name, and a model of
  workspace type 3.
- A model without an ID or a name, or whose workspace isn't listed, is skipped. The number of skipped models is
  logged. A kind of workspace, capacity, or endorsement that the service adds later never skips a model.
- The ID of a model is its `dbName`, which is also the name of its database in the service.
- A model has an XMLA endpoint if its workspace is on a dedicated capacity (`Premium`, not shared), unless it's a
  push model or an Excel workbook, which the XMLA endpoint doesn't show
  ([Microsoft Learn](https://learn.microsoft.com/fabric/enterprise/powerbi/service-premium-connect-tools)), or it's
  in the personal workspace, whose XMLA address has another format. Any other model is `ServiceOnly`.
- A model with a live connection to Analysis Services has the connection string of its server. Only the server and
  the database are read from it, so anything else, such as credentials, never reaches a connection that the
  application makes. A server with the `asazure` or `link` scheme is Azure Analysis Services
  ([Microsoft Learn](https://learn.microsoft.com/analysis-services/azure-analysis-services/analysis-services-server-alias)),
  which needs an access token of its own, so the model is `UnsupportedAzureAnalysisServices`. Any other server is
  an Analysis Services server of the organization, which the application connects to with the user's Windows
  identity. A connection string without a server isn't a live connection.
- The endorsement is `Promoted` for the gallery stage 1, `Certified` for 2, and `None` otherwise.

The web UI never receives the server of a model. A request identifies a model by its ID.

### Account picture

`GetAccountPictureAsync` sends `GET powerbi/version/201606/resource/userPhoto/?userId=<user principal name>` to the
service address with the access token. Any status other than success means that the account has no picture. The
media type comes from the first bytes of the picture, and only JPEG, PNG, GIF, and BMP are accepted, because the
web UI sets the `data:` URL as the source of an image element. A picture larger than 1 MiB is ignored.

### Errors

| Error code | Cause |
| --- | --- |
| `SignInRequired` | No account is signed in, or its access token can't be renewed without a window |
| `SignInFailed` | The account has no environment with the requested name, Microsoft Entra ID or the broker rejected the sign-in, or the sign-in page isn't on a sign-in site |
| `SignInTimedOut` | The user didn't complete the sign-in within five minutes |
| `SignInInProgress` | Another sign-in or sign-out is running, or its window is still open |
| `ServiceRequestFailed` | The Power BI service returned an unexpected status or a body that the host can't read, an address isn't an `https` address, or `PowerBIDiscoveryUrl` can't be used |
| Network error codes | A request didn't reach its server, or the server didn't respond in time |

The message of a `SignInFailed` error has only the MSAL error code, the error numbers of Microsoft Entra ID, and the
correlation ID, with which an administrator finds the sign-in in the sign-in log of the tenant. The message of a
`ServiceRequestFailed` error names the host and the status, or the JSON path of a member that can't be read.

## Rules

- Never take an authority, a client ID, an address, or a server from a request. Read them from the Power BI service
  again.
- Send an access token only to an `https` address, and set it on the request, never as a default header of a
  client.
- Never make an `MsalException` the inner exception of a `BravoException`, and never log one. Its message can
  contain the response of Microsoft Entra ID, which names the account and the tenant. Never log a token, a response
  body, or the name of a model or a workspace.
- Show a sign-in window only from `PowerBISignInManager.SignInAsync`. A credential never shows one.
- Don't let a request wait for another sign-in, and don't let a sign-in whose request stopped waiting change the
  profile.
- Never add the Microsoft Entra ID sign-in hosts to `TrustedSites`, and never let a route call `OpenSignInPage`.
- Never save the token cache without encryption, and never read or change the token cache of another program.
- Never rename a member of `SemanticModelConnectionMode` or `SemanticModelEndorsement`. The web UI shows its own text
  for each member name.

## Tests

No test signs in to a tenant, sends a request to Microsoft Entra ID or the Power BI service, shows the window of
the broker, or opens a browser.

- `PowerBISignInManagerTests` in `tests/Bravo.Core.Tests/PowerBIService` substitutes the two clients and advances
  a `FakeTimeProvider`. It covers the choice of the method, the five-minute timeout, the abort, the single
  sign-in, and the profile.
- `MsalSignInClientTests` runs MSAL itself against `TestEntra`, a handler that stands in for Microsoft Entra ID,
  and `TestSignInBrowser`, which posts the result of the sign-in page to MSAL's listener as a browser would.
  The client is created without the broker options, so the client that would use the broker uses the system
  browser too. The tests cover the parameters of the page, the token cache file, the claims challenge, the
  continuation in the system browser, the forced refresh, the error codes, and the sign-out. The token cache is a
  file in a temporary directory.
- `PowerBIGlobalServiceClientTests` and `SemanticModelSourceTests` respond through `TestPowerBIService` in place of
  the service. The registry tests use a key under `HKEY_CURRENT_USER\Software\Bravo.Tests`.
- `PowerBIServiceEndpointsTests` runs the routes on `TestApi`, which substitutes the clients and uses the real
  manager. `TestHost` substitutes `IEntraSignInClient`, so no test that builds the application can show a sign-in
  window. `BravoApplicationBuilderTests` still creates the `MsalSignInClient` that the application registers, which
  opens no file and no window. `BravoApplicationApiTests` lists the semantic models without a profile, which also
  fails if a service that a route takes isn't registered.

Check these by hand, with a real account: a sign-in with the broker and its window in front of the main form, a
sign-in with the system browser, a window that the user closes, a broker that fails and a broker without a network,
a rejection by Microsoft Entra ID through the broker, the silent sign-in at the next start, the sign-out (also out of
the broker), the renewal of a token after an hour, an account in a US Government cloud, and the semantic models of
each kind.
