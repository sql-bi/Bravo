import { createServer, type Server } from 'node:http';
import { closeServer, listenOnLoopback } from './loopback-server';

// The proxy server for a test. It listens on the loopback address, and the test's settings file sets it as the
// custom proxy. It doesn't forward any request. It responds to every request itself, either with the test's
// update feed or with status 407 and a Basic authentication challenge, for which no test has credentials. It
// records the URL of every request.

/** How the test proxy server responds: `answers` returns the update feed, `asks` returns status 407. */
export type TestProxyKind = 'answers' | 'asks';

export class TestProxyServer {

    readonly requests: string[] = [];

    private constructor(private readonly server: Server, private readonly port: number) { }

    static async start(kind: TestProxyKind, feed: string): Promise<TestProxyServer> {
        const server = createServer();
        const proxy = new TestProxyServer(server, await listenOnLoopback(server));
        server.on('request', (request, response) => {
            proxy.requests.push(request.url ?? '');
            if (kind === 'asks') {
                response.writeHead(407, { 'Proxy-Authenticate': 'Basic realm="test"', 'Content-Length': 0 });
                response.end();
            } else {
                response.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' });
                response.end(feed);
            }
        });

        return proxy;
    }

    /** The URL of the proxy server, in the format of the `address` proxy setting. */
    get address(): string {
        return `http://127.0.0.1:${this.port}/`;
    }

    close(): Promise<void> {
        return closeServer(this.server);
    }
}
