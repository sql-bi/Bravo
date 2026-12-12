/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

/**
 * Returns the token that every API call sends, or null when the page didn't get one. This is the only place in the
 * page that knows where the token comes from.
 */
export async function getApiToken(): Promise<string | null> {

    // In a browser, the token is in the fragment of the address that Bravo prints: #token=<token>. The browser never
    // sends the fragment to the server.
    return new URLSearchParams(location.hash.substring(1)).get("token");
}
