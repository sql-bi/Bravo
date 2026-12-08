# Model connections

The host opens Tabular Object Model connections to the Analysis Services instance that holds a model: the model of a
report that is open in Power BI Desktop, a server and database that Power BI Desktop specified when it started the
application as an external tool, or a semantic model of the signed-in account in the Power BI service. A use case
opens a connection for each operation and disposes it when the operation ends. No route opens a connection yet. The
features that read and change models call `ITabularConnectionFactory`.

The names follow the Analysis Services client libraries (`Server.Connect`, `AdomdConnection`) and
`DbDataSource.OpenConnectionAsync`, which returns a new, open connection that the caller disposes
([Microsoft Learn](https://learn.microsoft.com/dotnet/api/system.data.common.dbdatasource.openconnectionasync)).

## How it works

`BravoApplicationBuilder` calls `AddTabularConnections()`, which registers the factory and `ActivatedServers` as
singletons.

| Type | Project | Description |
| --- | --- | --- |
| `ITabularConnectionFactory` | `Bravo.Core` | Opens a connection to a server and a database, or to a semantic model by its ID |
| `ITabularConnection` | `Bravo.Core` | An open connection, with the database that holds the model |
| `ActivatedServers` | `Bravo.Core` | The servers and databases that the activations of the application specified |
| `TabularConnectionFactory` | `Bravo.Platform.Windows` | Opens the connections with the Analysis Services client library |
| `TabularServiceCollectionExtensions` | `Bravo.Desktop` | `AddTabularConnections` |

### Servers and databases

`OpenConnectionAsync` takes a server name and a database name: those of a report in the list of Power BI Desktop
reports, or those that Power BI Desktop specified on the command line. The server name comes from a request, and the
connection uses the user's Windows identity, so the host connects only to a server that it knows from another source:

- **The Analysis Services instance of a running Power BI Desktop.** A server name of the form `localhost:<port>` is
  compared, without regard to case, with the server name of each instance that `PowerBIDesktopInstance.GetInstances`
  returns, which connects to nothing. The data source comes from the instance: its IPv4 endpoint by address, as for
  the report list ([Power BI Desktop](power-bi-desktop.md#reports-and-connection-modes)).
- **A server that an activation specified.** Power BI Desktop specifies the server and the database of a report when it
  starts an external tool
  ([Microsoft Learn](https://learn.microsoft.com/power-bi/transform-model/desktop-external-tools-register)), and for a
  report with a live connection, the server that the report is connected to. `BravoApplication` adds the server and
  the database of every activation to `ActivatedServers` before it publishes the activation, because the web UI
  answers the activation with a request for that model ([single instance](single-instance.md)). Once the server name
  and the database name of the request match an activation, without regard to case, the host connects to the server
  that the request names, and only with that database. An activation whose command line has errors, or that specifies
  an empty name, adds nothing, and the servers stay until the application exits.

A server name of the form `localhost:<port>` that no instance has and that no activation specified with the database
fails with `ModelConnectionFailed`, without a connection attempt, because Power BI Desktop ends its Analysis Services
instance when the report is closed. Any other server fails with `ModelServerNotAllowed`. When Windows can't list the
instances, a server that an activation specified still connects, and any other `localhost:<port>` name fails with
`ModelConnectionFailed`, with the Windows error as the inner exception.

A server in the cloud, whose name starts with `powerbi://`, `pbiazure://`, `pbidedicated://`, `asazure://`, or
`link://`, is refused even when an activation specified it. Without an access token, the client library would sign
in to it by itself, in a window of its own. A semantic model of the Power BI service is opened by its ID with
`OpenSemanticModelConnectionAsync` instead.

### Semantic models

At every call, `OpenSemanticModelConnectionAsync` reads the profile of the signed-in account once and the account's
semantic models from the Power BI service ([Power BI service](power-bi-service.md#semantic-models)). It finds the model
by its ID without regard to case, and takes every value of the connection from the model and the profile, never from
the request. A model that the service doesn't list fails with `SemanticModelNotFound`.

- **XMLA endpoint.** The data source is the address of the workspace on the cluster of the account's tenant,
  `powerbi://<cluster host>/v1.0/myorg/<workspace name>`, with the workspace name URI-encoded
  ([Microsoft Learn](https://learn.microsoft.com/fabric/enterprise/powerbi/service-premium-connect-tools#connecting-to-a-premium-workspace)).
  `myorg` stands for the home tenant of the account, so a guest account doesn't reach the workspaces of another
  tenant. The connection authenticates with the account's access token. The database is found by its ID, which is
  the ID of the model and doesn't change when the model is renamed, and then by the name of the model.
- **Live connection to Analysis Services in the organization.** The host connects to the server and the database that
  the service returned, with the user's Windows identity. It never uses the rest of the connection string that the
  service returned.
- A model with a live connection to Azure Analysis Services, a live connection without a server or a database or to a
  server in the cloud, or a workspace without an XMLA endpoint fails with `SemanticModelConnectionNotSupported`.

### Connection string

`DbConnectionStringBuilder` writes the connection string, so a value that contains a separator stays one value. The
properties are those of the client libraries
([Microsoft Learn](https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services)):

| Property | Value |
| --- | --- |
| `Data Source` | The server name, the endpoint of the local instance, or the address of the workspace |
| `Connect Timeout` | 15 seconds, or 60 for the XMLA endpoint, which first locates the workspace and the model. Without a timeout, the library waits without limit for an instance that accepts the connection and doesn't respond |
| `Application Name` | `Bravo`, which identifies the connection in a trace |
| `Initial Catalog` | The model name, for a connection with an access token only |
| `Integrated Security` | `SSPI`, for a connection with the Windows identity only. It makes the library sign in silently, so the library never shows a sign-in window |

The connection string never contains a password or an access token.

### Access tokens

The factory gets the access token before it connects, while the request can still be canceled, and sets it with its
expiry time on the connection (`Server.AccessToken`). Microsoft discourages a token in the password of the connection
string, because the library can't refresh it. Shortly before the token expires, the library calls
`Server.OnAccessTokenExpired` on the thread of the operation that needs the token. The callback waits for
`IPowerBICredential.RefreshAccessTokenAsync`, which never shows a window, and throws the error of the credential, such
as `SignInRequired`, when the token can't be refreshed. While the factory connects, the factory throws that error. Once
the caller has the connection, the library's exception reaches the caller with the error of the credential among its
inner exceptions.

The library sends its requests to the Power BI service with HTTP clients of its own, which use the process default
proxy and send no trace context ([network and proxy](network-and-proxy.md#process-defaults)).

### Cancellation

The client library has no asynchronous API, and it can't cancel a connection attempt, so the attempt runs on the
caller's thread. The factory checks the cancellation token before it connects and after. It disposes a connection
that opened after the request was canceled, because a caller that stopped waiting would never dispose it.

### Errors

| Error code | Cause |
| --- | --- |
| `ModelServerNotAllowed` | Either no running Power BI Desktop has the server and no activation specified it with the database, or the server is in the cloud |
| `ModelConnectionFailed` | The connection failed, no running Power BI Desktop has the local server and no activation specified it, or Windows couldn't list the instances |
| `ModelDatabaseNotFound` | The server has no database for the model |
| `SemanticModelNotFound` | The Power BI service doesn't list the model for the account |
| `SemanticModelConnectionNotSupported` | The application can't connect to the semantic model |
| `SignInRequired` and the other codes of the [Power BI service](power-bi-service.md#errors) | The model list or the access token couldn't be read |
| Network error codes | A request of the library didn't reach its server, for example because the proxy requires credentials |

The client library doesn't document which exceptions a connection throws. Any failure of a connection is the
`ModelConnectionFailed` error, with the library's exception as the inner exception, unless the exception contains a
`BravoException`, such as `SignInRequired` from the token callback, or an `HttpRequestException` that has a network
error code. If it contains an `MsalException`, the error has no inner exception. Apart from the host that a network
error names, no message contains a server name, a database name, or a model ID, because the web UI shows the message
and the names come from the request.

## Rules

- Connect with the Windows identity only to the Analysis Services instance of a running Power BI Desktop, to a server
  and database that an activation specified, or to the server and database of a live connection that the Power BI
  service returned for a semantic model, and never to a server in the cloud.
- Take the data source of a local instance from the instance, and every value of a semantic model connection from the
  Power BI service, never from the request.
- Add an activation to `ActivatedServers` before it's published.
- Set the access token on the connection, never in the connection string, and always set a connect timeout.
- Never make an `MsalException` the inner exception of a `BravoException`. Its message can name the account.
- Keep no connection between two requests. A connection that stays open holds the model as it was when it opened,
  while the user goes on changing it in Power BI Desktop.

## Tests

No test connects to an Analysis Services instance, to Power BI Desktop, or to the Power BI service.

- `TabularConnectionFactoryTests` in `tests/Bravo.Platform.Windows.Tests/Tabular` passes functions that stand in for the
  profile, the instances of Power BI Desktop, and the connection of the library. The connection function records the
  connection string and the access token, and adds the test's databases to the server, which the Tabular Object Model
  allows without a connection. One test lets the library connect to a loopback port that the test opened and closed.
- `TabularConnectionFactoryProxyTests` lets the library send its requests through a test proxy on the loopback
  address. It sets the process defaults, so it's in the `ProcessNetworkDefaults` collection.
- `BravoApplicationRunTests` checks that the activation of the start and a redirected activation are added before
  they're published. `BravoApplicationBuilderTests` resolves the factory, which no route takes yet.

Check these by hand when a feature opens a connection: a report open in Power BI Desktop, from the list and as an
external tool; a report with a live connection to Analysis Services in the organization, started as an external tool;
a semantic model through the XMLA endpoint, also after it was renamed; a semantic model with a live connection to
Analysis Services in the organization; an operation that lasts longer than the access token; a token that the service
rejects, which must not show a window; and a connection through a proxy that requires authentication.
