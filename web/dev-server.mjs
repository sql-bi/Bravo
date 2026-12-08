import { readFileSync } from 'node:fs';
import path from 'node:path';
import { connectionFile, contentFolder, origin, port } from './dev.config.mjs';

// The webpack-dev-server options, which webpack.config.js passes to "webpack serve". The server serves the web UI
// to a browser: the development bundle, rebuilt on every change, and the static files in wwwroot. The page calls
// the API of a development build of the host, which dev-host.mjs starts. It's the same page that the main window
// shows. This server defines window.bravoHost before any of the page's scripts, as the host does in WebView2, so
// the web UI has no browser-specific code path.

const index = path.join(contentFolder, 'index.html');

function readConnection() {
    try {
        const { address, token } = JSON.parse(readFileSync(connectionFile, 'utf8'));
        return (address && token ? { address, token } : null);
    } catch (ignore) {
        return null;
    }
}

// Defines window.bravoHost the same way WebViewManager.CreateConnectionScript does in WebView2. The connection
// file is read on every request, so after a host restart, reloading the page is enough.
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

    // The page contains the API token, so no cache may store it
    response.setHeader('Cache-Control', 'no-store');

    const connection = readConnection();
    if (!connection) {
        response.statusCode = 503;
        response.setHeader('Content-Type', 'text/plain; charset=utf-8');
        response.end(
            'The development host is not running.\n\n' +
            'Start it with "npm run serve:host" in web/, wait for its window, and load this page again.\n' +
            'If a development build of Bravo is already running, close it first, because a second start is handed over to it.\n');
        return;
    }

    response.setHeader('Content-Type', 'text/html; charset=utf-8');
    response.end(createPage(connection));
}

/** The webpack-dev-server options. */
export default {
    // Listen only on the loopback address, because the page that this server returns contains the host's API token
    host: '127.0.0.1',
    port: port,
    allowedHosts: ['127.0.0.1'],
    static: { directory: contentFolder },
    hot: false,
    liveReload: true,
    // The overlay shows only build errors, and the page's runtime errors stay in the browser console
    client: { overlay: { errors: true, warnings: false, runtimeErrors: false } },
    setupMiddlewares: middlewares => {
        // servePage goes after the webpack-dev-server middlewares that validate a request's Host and Origin
        // headers, and before the middlewares that serve files, so only a request that passed both checks gets
        // the page with the token. If webpack-dev-server no longer has middlewares with these names, the
        // server fails at startup instead of serving the page unchecked.
        const checks = ['host-header-check', 'cross-origin-header-check'];
        const positions = checks.map(name => middlewares.findIndex(middleware => middleware.name === name));
        const missing = checks.filter(name => !middlewares.some(middleware => middleware.name === name));
        if (missing.length)
            throw new Error(`webpack-dev-server has no middleware named ${missing.join(', ')}, so the page would be served before its checks.`);

        middlewares.splice(Math.max(...positions) + 1, 0, { name: 'bravo-page', middleware: servePage });
        return middlewares;
    }
};
