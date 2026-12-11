import { cp } from "node:fs/promises";
import * as path from "node:path";
import { parseArgs } from "node:util";
import { FuseState, FuseV1Options, FuseVersion, flipFuses, getCurrentFuseWire } from "@electron/fuses";
import { packager } from "@electron/packager";

const { values } = parseArgs({
    options: {
        version: { type: "string" },
        host: { type: "string" },
        out: { type: "string" },
    },
});

if (!values.version || !values.host || !values.out) {
    throw new Error("Usage: node scripts/package.mts --version=<a.b.c.d> --host=<folder> --out=<folder>");
}

const shellPath = path.resolve(import.meta.dirname, "..");
const productName = "Bravo for Power BI";

const [appPath] = await packager({
    dir: shellPath,
    out: path.resolve(values.out),
    overwrite: true,
    platform: "win32",
    arch: "x64",
    name: "Bravo",
    executableName: "Bravo",
    // Windows Installer and the version resource of the executable accept only numeric versions.
    appVersion: values.version,
    icon: path.join(shellPath, "assets", "bravo.ico"),
    win32metadata: {
        FileDescription: productName,
        ProductName: productName,
    },
    asar: true,
    // Ship only the compiled JavaScript and package.json. Everything else in this folder is for development.
    ignore: file => !(file === "" || file === "/package.json" || file === "/dist" || file.startsWith("/dist/")),
});

// getHostPath in src/host.ts expects the host in this folder.
await cp(path.resolve(values.host), path.join(appPath, "resources", "host"), { recursive: true });

// Flip the fuses after packaging and before signing. Fuses not listed here keep Electron's defaults.
const executablePath = path.join(appPath, "Bravo.exe");
const fuses = {
    [FuseV1Options.RunAsNode]: false,
    [FuseV1Options.EnableNodeOptionsEnvironmentVariable]: false,
    [FuseV1Options.EnableNodeCliInspectArguments]: false,
    [FuseV1Options.GrantFileProtocolExtraPrivileges]: false,
    [FuseV1Options.OnlyLoadAppFromAsar]: true,
    [FuseV1Options.EnableEmbeddedAsarIntegrityValidation]: true,
};
await flipFuses(executablePath, { version: FuseVersion.V1, ...fuses });

const wire = await getCurrentFuseWire(executablePath);
for (const [option, enabled] of Object.entries(fuses)) {
    const fuse = Number(option) as FuseV1Options;
    if (wire[fuse] !== (enabled ? FuseState.ENABLE : FuseState.DISABLE)) {
        throw new Error(`Fuse ${FuseV1Options[fuse]} is not set to ${enabled}.`);
    }
}

console.log(`Packaged ${executablePath}`);
