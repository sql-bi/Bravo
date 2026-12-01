import { readFileSync } from 'node:fs';
import path from 'node:path';
import { connectionFile, contentFolder, origin, port } from './dev.config.mjs';

// The webpack-dev-server options, which webpack.config.js passes to "webpack serve". The server gives a browser
// the web UI: the development bundle, rebuilt at every change, and the static files of wwwroot. The page calls
// the API of a development build of the host, which dev-host.mjs starts. It is the same page that the main
// window shows: this server defines window.bravoHost before any script of the page, as the host does in
// WebView2, so the web UI has no code path of its own for a browser.

const index = path.join(contentFolder, 'index.html');

function readConnection() {
    try {
        const { address, token } = JSON.parse(readFileSync(connectionFile, 'utf8'));
        return (address && token ? { address, token } : null);
    } catch (ignore) {
        return null;
    }
}

// Defines window.bravoHost as PageConnectionScript.cs does in WebView2. The connection file is read at every
// request, so after the host was restarted it is enough to reload the page.
function createPage(connection) {
    const value = JSON.stringify(connection).replace(/</g, '\\u003c');
    const script = `<script>Object.defineProperty(window, "bravoHost", { value: Object.freeze(${value}), writable: false, configurable: false, enumerable: false });</script>`;

    const html = readFileSync(index, 'utf8');
    const firstScript = html.indexOf('<script');
    if (firstScript < 0)
        throw new Error(`${index} has no script to put the connection before.`);

    return `${html.slice(0, firstScript)}${script}\n    ${html.slice(firstScript)}`;
}

function servePage(request, response, next) {
    const url = new URL(request.url, origin);
    if (request.method !== 'GET' || (url.pathname !== '/' && url.pathname !== '/index.html')) {
        next();
        return;
    }

    // The page contains the API token: no cache may store it
    response.setHeader('Cache-Control', 'no-store');

    const connection = readConnection();
    if (!connection) {
        response.statusCode = 503;
        response.setHeader('Content-Type', 'text/plain; charset=utf-8');
        response.end(
            'The development host is not running.\n\n' +
            'Start it with "npm run serve:host" in web/, wait for its window, and load this page again.\n' +
            'If a development build of Bravo is already running, close it first: a second start is handed over to it.\n');
        return;
    }

    response.setHeader('Content-Type', 'text/html; charset=utf-8');
    response.end(createPage(connection));
}

/** The options of webpack-dev-server. */
export default {
    // Listen on the loopback address only: the page that this server returns contains the API token of the host
    host: '127.0.0.1',
    port: port,
    allowedHosts: ['127.0.0.1'],
    static: { directory: contentFolder },
    hot: false,
    liveReload: true,
    // The overlay shows build errors only: a runtime error of the page stays in the console of the browser
    client: { overlay: { errors: true, warnings: false, runtimeErrors: false } },
    setupMiddlewares: middlewares => {
        // servePage goes after the webpack-dev-server middlewares that validate the Host and Origin headers of
        // a request, and before the middlewares that serve files: only a request that passed both checks gets
        // the page with the token. If webpack-dev-server no longer has middlewares with these names, the
        // server fails at startup instead of serving the page unchecked.
        const checks = ['host-header-check', 'cross-origin-header-check'];
        const positions = checks.map(name => middlewares.findIndex(middleware => middleware.name === name));
        const missing = checks.filter(name => !middlewares.some(middleware => middleware.name === name));
        if (missing.length)
            throw new Error(`webpack-dev-server has no middleware named ${missing.join(', ')}: the page would be served before its checks.`);

        middlewares.splice(Math.max(...positions) + 1, 0, { name: 'bravo-page', middleware: servePage });
        return middlewares;
    }
};
