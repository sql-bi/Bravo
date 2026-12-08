import { execFile } from 'node:child_process';
import path from 'node:path';
import { promisify } from 'node:util';

// The Windows tools are run by their full path in System32, because a shell such as Git Bash puts other programs
// with the same names first in PATH

const execFileAsync = promisify(execFile);
const system = path.join(process.env.SystemRoot ?? 'C:\\Windows', 'System32');

export function whoami(args: string[]) {
    return execFileAsync(path.join(system, 'whoami.exe'), args);
}

/** Runs reg.exe and returns its output. Rejects when reg.exe exits with a code other than 0. */
export function reg(args: string[]) {
    return execFileAsync(path.join(system, 'reg.exe'), args);
}

/** Runs taskkill.exe. Rejects when taskkill.exe exits with a code other than 0. */
export function taskkill(args: string[]) {
    return execFileAsync(path.join(system, 'taskkill.exe'), args);
}

/** Runs a Windows PowerShell script and returns its output, with the variables in `env` added to the environment. */
export function powershell(script: string, env: Record<string, string> = {}) {
    return execFileAsync(path.join(system, 'WindowsPowerShell', 'v1.0', 'powershell.exe'), ['-NoProfile', '-NonInteractive', '-Command', script],
        { env: { ...process.env, ...env } });
}
