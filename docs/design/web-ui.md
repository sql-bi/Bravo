# Web UI

The web UI is the TypeScript page in `web/`. The host serves it and the page calls the host's HTTP API, in the
window and in a browser alike.

## Startup

- The page starts from the API token and `GET /api/application`. The host injects no script and no global
  object into the page.
- `web/controllers/api-token.ts` is the only module that knows where the token comes from, and the rest of the
  page never asks how the page is hosted.
- In a browser, the token is in the fragment of the address: `#token=<token>`. Browsers never send the fragment
  to a server, so the token still travels only in the `Authorization` header. The fragment stays in the address,
  so that a reload starts the page again.
- Without a token, or with one that the host refuses, the page says which address to open, and starts again
  when the fragment changes. Opening an address that differs only in its fragment doesn't reload a page.
- Settings, policies and telemetry have no API yet. Until they do, the page starts with its own default
  options, no policies and no telemetry.

## Routes of Bravo 1.x

- Wherever the new API has no route yet, the page still calls the route of Bravo 1.x, such as `api/GetOptions`.
  Those calls fail with 404 and the page carries on. Each one moves to the new API with the feature it belongs
  to.
