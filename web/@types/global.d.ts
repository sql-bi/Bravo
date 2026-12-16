import * as CodeMirror from 'codemirror';

declare global {
    // webpack replaces the expression process.env.NODE_ENV with its mode when it builds the bundle. The browser has no
    // process object.
    var process: {
        env: {
            NODE_ENV: "development" | "production"
        }
    };

    interface CodeMirrorElement extends HTMLElement {
        CodeMirror: CodeMirror.Editor
    }
}
