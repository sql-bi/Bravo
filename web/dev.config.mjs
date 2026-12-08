import path from 'node:path';
import { fileURLToPath } from 'node:url';

// The values that dev-server.mjs and dev-host.mjs share. The origin uses the loopback address 127.0.0.1, as the
// host API does. Chromium doesn't apply its Local Network Access checks to requests sent by a page that was
// loaded from a loopback address. See https://wicg.github.io/local-network-access/
const web = path.dirname(fileURLToPath(import.meta.url));

export const port = 8098;

/** The origin of the web UI in a browser. dev-host.mjs passes it to the host as --dev-origin. */
export const origin = `http://127.0.0.1:${port}`;

/** The connection file, which the host writes its API address and token to, and which dev-server.mjs reads. */
export const connectionFile = path.join(web, '.dev', 'host.json');

/** The static files of the web UI, the same files that a build copies next to the executable. */
export const contentFolder = path.join(web, 'wwwroot');

export const hostProject = path.join(web, '..', 'src', 'Bravo.Desktop');
