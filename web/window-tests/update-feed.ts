import { createServer, type Server } from 'node:http';
import { closeServer, listenOnLoopback } from './loopback-server';

// The update feed for a test. A development build has no update feed unless --dev-update-feed specifies one, so
// the application in a test reads this feed and never the published one.

/**
 * Returns the JSON text of an update feed for a single release, with the same members as the published feed. The
 * application reads `version`, `download` and `changelog`.
 */
export function feedOf(version: string, download: string): string {
    return JSON.stringify({ channel: 'Stable', version, download, changelog: 'https://github.com/sql-bi/Bravo/releases' });
}

/**
 * The feed for release 1.0.14, with the values from the published feed. 1.0.14 is older than any build under test,
 * so the update check finds no update.
 */
export const releasedFeed = feedOf('1.0.9805.22885', 'https://github.com/sql-bi/Bravo/releases/download/v1.0.14/Bravo.1.0.14.x64.msi');

/**
 * Serves a feed the same way as the published feed: encoded as UTF-16 LE with a byte order mark, with the content
 * type application/json and no charset.
 */
export class UpdateFeedServer {

    private constructor(private readonly server: Server, private readonly port: number) { }

    static async start(text: string): Promise<UpdateFeedServer> {
        const body = Buffer.concat([Buffer.from([0xFF, 0xFE]), Buffer.from(text, 'utf16le')]);
        const server = createServer((_, response) => {
            response.writeHead(200, { 'Content-Type': 'application/json' });
            response.end(body);
        });

        return new UpdateFeedServer(server, await listenOnLoopback(server));
    }

    get address(): string {
        return `http://127.0.0.1:${this.port}/currentversion.json`;
    }

    close(): Promise<void> {
        return closeServer(this.server);
    }
}
