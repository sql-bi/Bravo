# HTTP API

The page talks to the .NET side only through this API. Every route follows these conventions.

## Access

The API listens on loopback, which every browser tab and every user session on the machine can reach. It must
keep out pages from other origins and processes of other users. It doesn't defend against processes of the same
user, which can already read that user's files and memory.

- Every `/api` route requires the API token: `Authorization: Bearer <token>`. The token is random, generated
  when the application starts, and kept only in memory.
- The token travels only in that header, never in a cookie, a query string or a response. Browsers don't send
  the header on their own, so the API needs no anti-forgery check.
- There is no CORS policy. The host serves the page, so the page's calls are same-origin.
- Requests are rejected unless the `Host` header is `127.0.0.1` or `localhost`, which blocks DNS rebinding.
- Web UI files are served without the token. They contain no secrets.

## Routes

- All routes are under `/api`. Any other path is a web UI file or a 404.
- Path segments are lowercase kebab-case nouns, plural for collections.
- An operation that isn't a plain read or write is a `POST` to a verb under its resource.
- The API has no version: the page and the host always ship together.

## Errors

- Every error response is an RFC 9457 problem details object with a `traceId`.
- An expected failure adds a `code`, a name from a closed set, and uses the HTTP status that fits. The page
  picks the translated message by `code`. An error without a `code` is a bug or a misuse of the API.
- An exception returns 500, or 400 when the request can't be read. A caller with the token also gets the
  exception message in `detail` and the full exception text, stack trace included, in `exception`: the page
  shows the message in its error panel and the full text in its diagnostics pane. Other callers get neither,
  because the text holds local paths.

## JSON

- Property names are camelCase. Null properties are omitted.
- Enums travel as their member names in camelCase, never as numbers.
- Requests are read strictly, so that a page that drifts from the API fails at once instead of sending
  defaults. An unknown property, a name in another case, a repeated property, a missing constructor parameter
  without a default value, a null in a non-nullable property or an enum sent as a number returns 400.
