import { spawnSync } from 'node:child_process';
import { readdir, readFile, rm } from 'node:fs/promises';
import path from 'node:path';

// Takes screenshots of the web UI in the main window, and compares the screenshots of two builds of the bundle.
// This is how a change of the build tools (webpack, a loader, Less) is checked: no test fails when such a
// change drops or rewrites a CSS declaration.
//
//   npm run screens -- take <name>              takes the screenshots of the bundle next to Bravo.exe
//   npm run screens -- compare <name> <name>    compares two sets of screenshots, byte for byte
//
// A set is the folder artifacts/screens/<name>, which "take" replaces. "compare" lists the screenshots that
// differ or that only one set has. It exits with code 1 if it lists any, and with code 2 if it cannot compare.
//
// "take" needs the development bundle next to Bravo.exe: "npm run build:UI" in web/, then
// "dotnet build src/Bravo.Desktop -c Release" at the repository root. To take the screenshots of a release
// bundle, copy its js and css folders over the ones in artifacts/bin/Bravo.Desktop/release/wwwroot first.
//
// Browser rendering varies with the machine (https://playwright.dev/docs/test-snapshots), so the repository
// has no reference screenshots, and two sets are comparable only if one machine took both, one right after the
// other.

const web = path.join(import.meta.dirname, '..');
const sets = path.join(web, '..', 'artifacts', 'screens');
const usage = 'Usage: npm run screens -- take <name>, or npm run screens -- compare <name> <name>';

class UsageError extends Error { }

function setFolder(name: string | undefined): string {
    if (!name || !/^[A-Za-z0-9][\w.-]*$/.test(name))
        throw new UsageError(`A set of screens is named by letters, digits, ".", "-" and "_": ${name ?? 'no name'}. ${usage}`);
    return path.join(sets, name);
}

async function screensOf(folder: string): Promise<string[]> {
    const names = await readdir(folder).catch((): string[] => []);
    return names.filter(name => name.endsWith('.png')).sort();
}

/**
 * Deletes the folder of the set, then runs take-screens.ts with the Playwright Test of node_modules and
 * playwright.screens.config.ts. take-screens.ts gets the folder in the BRAVO_SCREENS_FOLDER environment
 * variable.
 */
async function take(name: string): Promise<number> {
    const folder = setFolder(name);
    await rm(folder, { recursive: true, force: true });

    const playwright = path.join(web, 'node_modules', '@playwright', 'test', 'cli.js');
    const result = spawnSync(process.execPath, [playwright, 'test', '--config', path.join(web, 'playwright.screens.config.ts')],
        { cwd: web, stdio: 'inherit', env: { ...process.env, BRAVO_SCREENS_FOLDER: folder } });
    if (result.status === 0)
        console.log(`The screens are in ${folder}.`);
    return result.status ?? 1;
}

async function compare(first: string, second: string): Promise<number> {
    const folders = [setFolder(first), setFolder(second)];
    const [a, b] = await Promise.all(folders.map(screensOf));
    for (const [index, screens] of [a, b].entries()) {
        if (!screens.length)
            throw new UsageError(`The set ${folders[index]} has no screen: take it with "npm run screens -- take ${[first, second][index]}".`);
    }

    const differences: string[] = [];
    for (const screen of [...new Set([...a, ...b])].sort()) {
        if (!a.includes(screen) || !b.includes(screen)) {
            differences.push(`${screen}: only in ${a.includes(screen) ? first : second}`);
            continue;
        }
        const [one, other] = await Promise.all(folders.map(folder => readFile(path.join(folder, screen))));
        if (!one.equals(other))
            differences.push(`${screen}: the images differ`);
    }

    const count = new Set([...a, ...b]).size;
    if (!differences.length) {
        console.log(`The ${count} screens of ${first} and ${second} are the same bytes.`);
        return 0;
    }

    console.log(`${differences.length} of the ${count} screens of ${first} and ${second} differ:`);
    for (const difference of differences)
        console.log(`  ${difference}`);
    return 1;
}

async function run(args: string[]): Promise<number> {
    const [command, ...names] = args;
    if (command === 'take' && names.length === 1)
        return await take(names[0]);
    if (command === 'compare' && names.length === 2)
        return await compare(names[0], names[1]);
    throw new UsageError(usage);
}

run(process.argv.slice(2)).then(code => {
    process.exitCode = code;
}, (error: unknown) => {
    if (!(error instanceof UsageError))
        throw error;
    console.error(error.message);
    process.exitCode = 2;
});
