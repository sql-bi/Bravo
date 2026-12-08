import { defineConfig } from 'orval';

// Orval generates the TypeScript client for the host API from src/Bravo.Api/openapi.json. OpenApiDocumentTests, in
// tests/Bravo.Api.Tests, fails when that file doesn't match the host's routes. Git ignores the output folder,
// because every build script generates the client again.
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
                // Every generated function sends its request through hostFetch, which adds the host API's base URL
                // and bearer token.
                mutator: {
                    path: './controllers/host-fetch.ts',
                    name: 'hostFetch'
                },
                fetch: {
                    // A generated function returns only the response body, without the status and headers,
                    // because hostFetch throws a HostProblem for an error response.
                    includeHttpResponseReturnType: false
                }
            }
        }
    }
});
