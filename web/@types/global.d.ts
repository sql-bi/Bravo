import * as CodeMirror from 'codemirror';
import { HostConnection } from '../controllers/host-fetch';

declare global {
    interface Window {
        /**
         * The host API base URL and bearer token. The object is defined before any script of the page runs. In
         * the main window, the host defines it through WebView2 (`WebViewManager.CreateConnectionScript`). In a
         * browser, the development server defines it (`dev-server.mjs`).
         */
        readonly bravoHost?: HostConnection
    }

    interface CodeMirrorElement extends HTMLElement {
        CodeMirror: CodeMirror.Editor
    }
}