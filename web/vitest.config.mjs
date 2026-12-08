import { defineConfig } from 'vitest/config';

// Configuration for the Vitest unit tests in tests/. The tests import the TypeScript sources that webpack bundles,
// and Vite compiles them. They run in jsdom, because many web UI modules access document when they're imported.
export default defineConfig({
    test: {
        // The default pattern also matches *.spec.ts, the Playwright window tests in window-tests/
        include: ['tests/**/*.test.ts'],
        environment: 'jsdom',

        // chartjs-chart-treemap imports "chart.js/helpers", which is a directory. Node.js rejects a directory
        // import in an ES module (ERR_UNSUPPORTED_DIR_IMPORT). An inlined package is processed by Vite, which
        // resolves the import as webpack does. view/scene-analyze-model.ts imports the package, so a test loads
        // it whenever the module under test imports that view, directly or through other modules.
        server: { deps: { inline: ['chartjs-chart-treemap'] } },

        // Restore every spy and every stubbed global before each test, so that no test depends on a mock
        // left by an earlier test
        restoreMocks: true,
        unstubGlobals: true
    }
});
