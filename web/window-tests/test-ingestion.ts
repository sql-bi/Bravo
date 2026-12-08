import { createServer, type IncomingMessage, type Server } from 'node:http';
import { gunzipSync } from 'node:zlib';
import { closeServer, listenOnLoopback } from './loopback-server';

// The Application Insights ingestion endpoint for a test, on the loopback address. The application sends its
// telemetry to it when --dev-telemetry-endpoint specifies it, so no item from a test reaches an Application
// Insights resource. The endpoint accepts and records every item. Two clients post to it: the web UI, with a
// cross-origin request that follows a CORS preflight request, and the host, with gzip-compressed
// newline-delimited JSON.

/** A telemetry item in the JSON format that the Application Insights SDKs post. */
export interface TelemetryItem {
    name: string
    tags: Record<string, string>
    data: { baseType: string, baseData: { name?: string, properties?: Record<string, string> } }
}

export class TestIngestion {

    readonly items: TelemetryItem[] = [];

    private constructor(private readonly server: Server, private readonly port: number) { }

    /** Starts the endpoint. Its CORS headers allow `pageOrigin`, the origin of the web UI. */
    static async start(pageOrigin: string): Promise<TestIngestion> {
        const server = createServer();
        const ingestion = new TestIngestion(server, await listenOnLoopback(server));
        server.on('request', async (request, response) => {
            const cors = { 'Access-Control-Allow-Origin': pageOrigin };
            if (request.method === 'OPTIONS') {
                response.writeHead(204, {
                    ...cors,
                    'Access-Control-Allow-Methods': 'POST',
                    'Access-Control-Allow-Headers': request.headers['access-control-request-headers'] ?? ''
                });
                response.end();
                return;
            }

            const items = parseItems(await readBody(request));
            ingestion.items.push(...items);
            response.writeHead(200, { ...cors, 'Content-Type': 'application/json' });
            response.end(JSON.stringify({ itemsReceived: items.length, itemsAccepted: items.length, errors: [] }));
        });

        return ingestion;
    }

    /** Gets the origin of the endpoint, which is the value that the fixture passes as --dev-telemetry-endpoint. */
    get origin(): string {
        return `http://127.0.0.1:${this.port}`;
    }

    close(): Promise<void> {
        return closeServer(this.server);
    }
}

async function readBody(request: IncomingMessage): Promise<string> {
    const chunks: Buffer[] = [];
    for await (const chunk of request)
        chunks.push(<Buffer>chunk);

    const body = Buffer.concat(chunks);
    return (request.headers['content-encoding'] === 'gzip' ? gunzipSync(body) : body).toString('utf8');
}

// The web UI posts a JSON array. The host posts newline-delimited JSON, one item per line.
function parseItems(body: string): TelemetryItem[] {
    const text = body.trim();
    if (text.startsWith('['))
        return <TelemetryItem[]>JSON.parse(text);

    return text.split('\n').filter(line => line.trim()).map(line => <TelemetryItem>JSON.parse(line));
}
