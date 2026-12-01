import type { Server } from 'node:http';
import type { AddressInfo } from 'node:net';

// Helpers for the HTTP servers of the tests. A test server listens on the loopback address 127.0.0.1, on a port
// that the operating system assigns.

/** Starts listening and returns the assigned port. */
export async function listenOnLoopback(server: Server): Promise<number> {
    await new Promise<void>((resolve, reject) => {
        server.once('error', reject);
        server.listen(0, '127.0.0.1', resolve);
    });

    return (<AddressInfo>server.address()).port;
}

/** Closes the server and every connection that is still open. */
export function closeServer(server: Server): Promise<void> {
    server.closeAllConnections();
    return new Promise(resolve => server.close(() => resolve()));
}
