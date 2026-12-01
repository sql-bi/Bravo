import { defineConfig } from 'orval';

// Orval generates the TypeScript client of the host API from src/Bravo.Api/openapi.json. OpenApiDocumentTests, in
// tests/Bravo.Api.Tests, fails when that file differs from the routes of the host. Git ignores the output folder:
// every build script generates the client again.
export default defineConfig({
    bravo: {
        input: {
            target: '../src/Bravo.Api/openapi.json'
        },
        output: {
            target: './generated/bravo.ts',
            client: 'fetch',
            mode: 'single',
            override: {
                // Every generated function sends its request through hostFetch, which adds the base URL and the
                // bearer token of the host API.
                mutator: {
                    path: './controllers/host-fetch.ts',
                    name: 'hostFetch'
                },
                fetch: {
                    // A generated function returns the response body alone, without the status and the headers:
                    // hostFetch throws a HostProblem for an error response.
                    includeHttpResponseReturnType: false
                }
            }
        }
    }
});
