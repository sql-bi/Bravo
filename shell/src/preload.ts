import { contextBridge, ipcRenderer } from "electron";
import type { BravoShell } from "./bravo-shell";

const bravoShell: BravoShell = {
    getApiToken: () => ipcRenderer.invoke("getApiToken" satisfies keyof BravoShell),
};

contextBridge.exposeInMainWorld("bravoShell", bravoShell);
