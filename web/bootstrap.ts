/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

// Entry point of the web UI. The app's modules read the global CONFIG as soon as they load, so this file gets
// CONFIG from the host first and imports the app afterwards.

type Bootstrap = Omit<typeof CONFIG, "address" | "token">;

async function start() {

    // In a browser, the API token comes from the URL fragment: #token=<token>
    const token = new URLSearchParams(location.hash.substring(1)).get("token");

    let bootstrap: Bootstrap;
    try {
        const response = await fetch("/api/bootstrap", { headers: { "Authorization": `Bearer ${token}` }, cache: "no-store" });
        if (!response.ok)
            throw new Error(`The bootstrap call returned ${response.status}.`);

        bootstrap = await response.json();
    } catch (error) {
        console.error(error);
        document.querySelector(".root").textContent = "Bravo can't connect to its host. In a browser, open the address the host printed when it started.";
        window.addEventListener("hashchange", () => location.reload());
        return;
    }

    globalThis.CONFIG = { ...bootstrap, address: location.origin, token: token };

    await import(/* webpackMode: "eager" */ "./main");
}

start();
