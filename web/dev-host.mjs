import { spawn } from 'node:child_process';
import { existsSync, rmSync } from 'node:fs';
import { connectionFile, hostProject, origin } from './dev.config.mjs';

// Builds and starts a development build of the host for running the web UI in a browser. --dev-origin makes the
// API allow the development server's origin, and --dev-connection-file makes the host write its API address and
// token to the file that dev-server.mjs reads. The main window opens as it does on every startup, and closing it
// stops the host.

// Delete any connection file that a killed host left behind, because it would point the page to a host that is no
// longer running.
rmSync(connectionFile, { force: true });

const host = spawn(
    'dotnet',
    ['run', '--project', hostProject, '-c', 'Release', '--', `--dev-origin=${origin}`, `--dev-connection-file=${connectionFile}`],
    { stdio: 'inherit' });

let ready = false;
const watch = setInterval(() => {
    if (existsSync(connectionFile)) {
        ready = true;
        clearInterval(watch);
        console.log(`The host is ready. Start the page with "npm run serve:UI" and open ${origin}`);
    }
}, 500);

host.on('exit', code => {
    clearInterval(watch);
    if (!ready && code === 0) {
        // Exit code 0 without a connection file means that a development build was already running, and this
        // launch was handed over to that single instance. The --dev-* options of this launch had no effect.
        console.error('A development build of Bravo is already running, and this launch was handed over to it. Close its window and start again.');
        process.exit(1);
    }

    process.exit(code ?? 1);
});
