import * as CodeMirror from 'codemirror';

declare global {
    interface CodeMirrorElement extends HTMLElement {
        CodeMirror: CodeMirror.Editor
    }
}
