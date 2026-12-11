import { defineConfig } from "@playwright/test";

export default defineConfig({
    testDir: "tests",
    // The first start after a build takes much longer than the others.
    timeout: 60_000,
});
