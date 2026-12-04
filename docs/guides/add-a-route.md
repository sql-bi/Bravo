# How to add a route to the API

Conventions for every route:

- A route names a resource, such as `/options`. An operation that is not a create, read, update or delete is a
  `POST` on the resource with a verb as the last path segment, such as `POST /browser/open`.
- A `GET` changes no state, opens no dialog and starts no process.
- No route opens a dialog as a side effect. The web UI asks for a file or a folder in a separate request and
  passes the path to the operation. It asks for a file with `POST /files/choose`; a new kind of file is a new
  `FileType` member.
- An operation runs inside its request, and the web UI cancels it by aborting the request. An asynchronous
  handler therefore takes a `CancellationToken`.

Steps:

1. Map the route in its resource's endpoints class, such as `OptionsEndpoints`. A new resource gets a folder,
   a class with a `Map...` method, and a call in `ApiApplicationExtensions.MapRoutes`. A route mapped there
   requires the token and gets the 401 and 500 responses declared for it.
2. Give it `WithName`, `WithTags` and `WithSummary`. The name is the operation ID: it becomes the name of the
   TypeScript function and never changes. The handler is a named static method that returns typed results.
   `ProducesValidationProblem` and `ProducesProblem` declare the error responses that the typed results do not
   show.
3. Define the request and response types as records in the resource's folder. Use `required` for a member that
   always has a value and a nullable type for one that may be absent. Make every request and response type
   public, and nothing else. There are two reasons: validation code is generated only for public types, and
   the document's descriptions, which come from the `<summary>` of a type and of its members, are read only
   for public types. Neither mechanism reports a non-public type; a test of the document fails for it instead.
   Write each `<summary>` for a reader of the API, using the JSON names.
4. Validate with data annotations or `IValidatableObject` on the types and with attributes on the parameters.
   Test each rule through the route, because nothing reports a type that validation does not see.
5. A use case reports an error that the web UI must distinguish by throwing `BravoException`
   (`Bravo.Core.Errors`) with an `ErrorCode` member. Add a member when none describes what happened. The
   response is 409 with the member name as its code. An error of the route itself is a typed problem result
   with its status and, in its `code` member, the name of an `ApiProblemCode` member. Together, `ErrorCode` and
   `ApiProblemCode` are the contract's codes: a problem with any other code is returned with the code for its
   status.
6. Test the route in `tests/Bravo.Api.Tests` on `TestApi`: the API as the application composes it, on an
   in-memory server, with a clock that the test advances.
7. Regenerate the document and commit `src/Bravo.Api/openapi.json` with the change. Until the file matches the
   routes, `OpenApiDocumentTests` fails and says so.
