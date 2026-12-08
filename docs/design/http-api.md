# HTTP API

The web UI communicates with the host only through an HTTP API that the host serves on the loopback address.
This document describes what all routes have in common: the server, security, error responses, JSON
conventions, host events, and the OpenAPI contract. Each module adds its own routes.

## How it works

The API is implemented in `Bravo.Api` as an ASP.NET Core minimal API. The host calls `UseLoopbackServer()`,
`AddApi()`, and `UseApi()`. `TestApi` in `tests/Bravo.Api.Tests` calls the last two on an in-memory server.

- **Server.** Kestrel listens for HTTP requests on `127.0.0.1`, on a port that Windows assigns when the host
  starts. After the host has started, `IApiAddressProvider` returns the base URL.
- **Token.** Each process generates an `ApiToken`, which is 32 random bytes kept only in memory. Every request
  must include it as a bearer token. The fallback authorization policy enforces this, so routes don't need any
  code for it, and a request without the token gets a 401 response for any path.
- **Host filtering.** The `Host` header must be `127.0.0.1`. This check prevents DNS rebinding
  attacks.
- **CORS.** The web UI and the API have different origins, so every request from the web UI is cross-origin.
  The CORS policy allows the origins in `ApiOptions.AllowedOrigins`, without wildcards or credentials. The
  application host adds the origin of the web UI in the main window, and `--dev-origin` adds one more in a
  development build.
- **Errors.** Every error response is a problem details object
  ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)) with a `code` member, regardless of whether the
  error comes from a route handler, validation, middleware, or an exception. The web UI uses the code to select
  the text it displays.
- **Events.** The host notifies the web UI through `IHostEventPublisher`. The web UI reads events by long
  polling `GET /events`. `HostEventBuffer` stores the most recent events and completes waiting requests when an
  event is published, when the poll timeout elapses, or when the host starts shutting down.
- **Contract.** `src/Bravo.Api/openapi.json` is the contract between the host and the web UI, and the web
  UI's TypeScript client is generated from it. `OpenApiDocumentTests` generates the OpenAPI document
  from the routes and fails if the document differs from the file. Its explicit test `WriteContractFile`
  writes the generated document to the file:
  `dotnet test --project tests/Bravo.Api.Tests -c Release --explicit only`.

### Problem codes

The codes are a closed set, defined by the `ProblemCode` schema in the contract. They come from two enums:

- `ErrorCode` (`Bravo.Core`) lists the errors that a use case anticipates. The use case throws a
  `BravoException` with the code and an English message. `BravoExceptionHandler` responds with status 409, the
  code, and the message, and logs the exception as a warning, so the use case doesn't have to log it.
- `ApiProblemCode` lists the errors that the API itself detects. The API selects the code from the response
  status.

Any other exception is unexpected. The response has status 500 and the code `Unexpected`, and it contains no
details about the exception, which is logged as an error and sent as [telemetry](telemetry.md). If a problem has a code that isn't in the set, the
API replaces it with the code for the response status.

### JSON

Property names use camelCase. Enums are serialized as member names, and numeric enum values are rejected.
Numbers are never read from strings. The API never writes `null`. A property without a value is omitted, and
no schema in the contract allows `null`.

## Rules

- Name each route after a resource, such as `/application`. If an operation isn't a create, read, update, or
  delete, make it a `POST` on the resource with a verb as the last path segment.
- Make sure a `GET` doesn't change state, open a dialog, or start a process.
- Don't open a dialog as a side effect of a route. If an operation needs a file or a folder, the web UI asks
  for it in a separate request and passes the path to the operation.
- Run an operation within its request. The web UI cancels an operation by aborting the request, so asynchronous
  handlers must take a `CancellationToken`.
- Don't register ASP.NET Core Data Protection, which `AddAuthentication` and `AddAntiforgery` add. It reads a
  key directory in the user profile when the host starts and creates a key there, and the API doesn't protect
  any data. `AddApiSecurity` registers the authentication services that the token handler needs.
- Never log the token, and never send it in a URL or a cookie. When the API logs a request, it logs the path
  without the query string, which might contain values that must not be logged.
- Map each route in its resource's endpoints class, in a `Map...` method that
  `ApiApplicationExtensions.MapRoutes` calls. Routes mapped this way require the token and declare the 401 and
  500 responses.
- Give each route `WithName`, `WithTags`, and `WithSummary`. The name is the operation ID. It becomes the name
  of the TypeScript function, so never change it. Write the handler as a named static method that returns typed
  results. Use `ProducesValidationProblem` and `ProducesProblem` to declare error responses that the typed
  results don't show.
- Define request and response types as public records in their resource's folder. Use `required` for a
  member that always has a value and a nullable type for a member that can be absent. The types must be public
  because validation code and contract descriptions are generated only for public types, and nothing reports a
  type that isn't. Keep the endpoints class internal.
- Treat the `<summary>` of a request or response type, and of each member, as its description in the contract.
  Write it for the reader of the API, use the JSON names, and include everything the reader needs, because
  `<remarks>` isn't part of the contract.
- Validate with data annotations or `IValidatableObject` on the types and with attributes on the parameters.
  Test each rule through its route.
- To report an error that the web UI must be able to distinguish, throw a `BravoException` with an `ErrorCode`
  member. Add a member if no existing one describes the error. Never change the meaning of a member name, and
  add a text in the web UI for every new member.
- When you change a route, a request type, or a response type, write `openapi.json` again with
  `WriteContractFile` and commit it with the change. Review the difference in the file before you commit it.
- Test routes with `TestApi`, which runs the API the same way the application composes it and uses a clock that
  the test controls.
