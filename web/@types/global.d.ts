import * as CodeMirror from 'codemirror';
import { HostConnection } from '../controllers/host-fetch';

declare global {
    interface Window {
        /**
         * The base URL and the bearer token of the host API. It is defined before any script of the page runs:
         * in the main window by the host, through WebView2 (`PageConnectionScript.cs`); in a browser by the
         * development server (`dev-server.mjs`).
         */
        readonly bravoHost?: HostConnection
    }

    interface CodeMirrorElement extends HTMLElement {
        CodeMirror: CodeMirror.Editor
    }
}