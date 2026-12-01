import { spawn } from 'node:child_process';
import { existsSync, rmSync } from 'node:fs';
import { connectionFile, hostProject, origin } from './dev.config.mjs';

// Builds and starts a development build of the host for the web UI in a browser. --dev-origin makes the API
// allow the origin of the development server, and --dev-connection-file makes the host write its API address
// and token to the file that dev-server.mjs reads. The main window opens as at every start; closing it stops
// the host.

// Delete a connection file that a killed host left behind: it would point the page to a host that no longer
// runs.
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
        // Exit code 0 and no connection file: a development build was already running, and the single instance
        // handed this start over to it. The --dev-* options of this start had no effect.
        console.error('A development build of Bravo is already running, and this start was handed over to it: close its window and start again.');
        process.exit(1);
    }

    process.exit(code ?? 1);
});
