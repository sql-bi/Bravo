/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import type { BravoShell } from "../shell/src/bravo-shell";

declare global {
    interface Window {
        bravoShell?: BravoShell
    }
}

const browser: BravoShell = {

    // In a browser, the API token comes from the URL fragment: #token=<token>
    getApiToken: async () => new URLSearchParams(location.hash.substring(1)).get("token")
};

// The rest of the page calls the shell through this object and never checks which of the two it got.
export const shell: BravoShell = window.bravoShell ?? browser;
