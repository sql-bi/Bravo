/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock("../../main", async () => (await import("../main-mock")).createMainMock());

import { Telemetry } from '../../controllers/telemetry';
import { TelemetryDetails } from '../../generated/bravo';
import { optionsController } from '../../main';

/** A telemetry item in the JSON format that the Application Insights SDK posts to the ingestion endpoint. */
interface Envelope {
    name: string
    tags: Record<string, string>
    data: { baseType: string, baseData: { name?: string, message?: string, properties?: Record<string, string> } }
}

/** Replaces XMLHttpRequest. It records the URL and body of every request that the SDK makes, and sends nothing. */
class RecordingXhr {
    static readonly posts: { url: string, envelopes: Envelope[] }[] = [];
    private url: string;

    open(_method: string, url: string) {
        this.url = url;
    }

    setRequestHeader() { }

    send(body: string) {
        RecordingXhr.posts.push({ url: this.url, envelopes: <Envelope[]>JSON.parse(body) });
    }
}

const details: TelemetryDetails = {
    connectionString: "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:9",
    userId: "user-of-the-test",
    sessionId: "session-of-the-test",
    version: "1.2.3-test.4",
    properties: { ProductName: "Bravo", InstallScope: "PerUser" }
};

describe("Telemetry", () => {

    let consent: boolean;
    let telemetry: Telemetry;

    /**
     * Sets the value that optionsController.getOption returns for telemetryEnabled, which is the policy value or
     * the user option, and calls the "telemetryEnabled.change" event listener.
     */
    function changeConsent(given: boolean) {
        consent = given;
        const [, listener] = vi.mocked(optionsController.on).mock.calls.find(([event]) => event === "telemetryEnabled.change");
        (<() => void>listener)();
    }

    /** Flushes the SDK buffer and returns every item that the SDK has posted. */
    function sentItems(): Envelope[] {
        telemetry.appInsights?.flush(false);
        return RecordingXhr.posts.flatMap(post => post.envelopes);
    }

    function namesOf(items: Envelope[]) {
        return items.map(item => item.data.baseData.name);
    }

    /** Returns the custom events among the items, without the SDK's internal log messages. */
    function eventsOf(items: Envelope[]) {
        return items.filter(item => item.data.baseType === "EventData");
    }

    /** Simulates a page reload: unloads the current Telemetry's SDK, then creates a new Telemetry. */
    function reloadPage() {
        telemetry.appInsights?.unload(false);
        RecordingXhr.posts.length = 0;
        telemetry = new Telemetry(details);
    }

    beforeEach(() => {
        RecordingXhr.posts.length = 0;
        sessionStorage.clear();
        localStorage.clear();
        vi.stubGlobal("XMLHttpRequest", RecordingXhr);
        consent = true;
        vi.mocked(optionsController.getOption).mockImplementation((option: string) => option === "telemetryEnabled" ? consent : undefined);
        vi.mocked(optionsController.on).mockReset();
    });

    afterEach(() => {
        telemetry?.appInsights?.unload(false);
        telemetry = undefined;
        vi.useRealTimers();
    });

    it("sends a Start event to the host's endpoint, with the user, session, version and host properties", () => {
        telemetry = new Telemetry(details);

        const items = sentItems();

        expect(RecordingXhr.posts.map(post => post.url)).toEqual(["http://127.0.0.1:9/v2/track"]);
        expect(namesOf(items)).toEqual(["Start"]);
        expect(items[0].tags).toMatchObject({
            "ai.user.id": "user-of-the-test",
            "ai.session.id": "session-of-the-test",
            "ai.application.ver": "1.2.3-test.4"
        });
        expect(items[0].data.baseData.properties).toMatchObject({ ProductName: "Bravo", InstallScope: "PerUser" });
    });

    it("sends what the page tracks but no page view timings", () => {
        telemetry = new Telemetry(details);

        telemetry.trackPage("Welcome");
        telemetry.appInsights.trackPageViewPerformance({ name: "Welcome" });

        expect(sentItems().map(item => item.data.baseType)).toEqual(["EventData", "PageviewData"]);
    });

    it("sends the SDK's critical errors, including the user agent at startup and on each page, as 1.0.x did", () => {
        vi.useFakeTimers();
        telemetry = new Telemetry(details);

        telemetry.trackPage("Welcome");
        telemetry.appInsights.appInsights.core.logger.throwInternal(1, 1, "A failure of the SDK", undefined, true);
        // The SDK sends its internal log messages 10 seconds after it queued the first one, which is the default
        // value of its diagnosticLogInterval setting
        vi.advanceTimersByTime(10_000);

        const messages = sentItems().filter(item => item.data.baseType === "MessageData").map(item => item.data.baseData.message);
        expect(messages).toEqual([
            expect.stringContaining(navigator.userAgent),
            expect.stringContaining(navigator.userAgent),
            expect.stringContaining("A failure of the SDK")
        ]);
    });

    it("when turned off, drops pending items and stops sending; when turned back on, sends again", () => {
        telemetry = new Telemetry(details);
        telemetry.track("Waiting");

        changeConsent(false);
        telemetry.track("Off");
        expect(sentItems()).toEqual([]);

        changeConsent(true);
        telemetry.track("On");
        expect(namesOf(sentItems())).toEqual(["On"]);
    });

    it("when off at startup, creates no sender until the user turns it on, then sends the Start event", () => {
        consent = false;
        telemetry = new Telemetry(details);
        expect(telemetry.appInsights).toBeUndefined();

        changeConsent(true);

        expect(namesOf(sentItems())).toEqual(["Start"]);
    });

    it("never creates a sender without a connection string, whatever the user chooses", () => {
        telemetry = new Telemetry({ ...details, connectionString: undefined });

        telemetry.track("Something");
        telemetry.destroy();

        expect(telemetry.enabled).toBe(false);
        expect(telemetry.appInsights).toBeUndefined();
        expect(optionsController.on).not.toHaveBeenCalled();
    });

    it("stores no cookies and nothing in local storage, and keeps pending items in the page's session storage", () => {
        telemetry = new Telemetry(details);
        telemetry.track("Waiting");

        expect(document.cookie).toBe("");
        expect(localStorage.length).toBe(0);
        expect(sessionStorage.getItem("AI_buffer")).toContain("Waiting");
    });

    it("resends, when the page reloads, the items it posted but got no response for", () => {
        telemetry = new Telemetry(details);
        telemetry.track("Unanswered");
        expect(namesOf(sentItems())).toEqual(["Start", "Unanswered"]);

        reloadPage();

        expect(namesOf(eventsOf(sentItems()))).toEqual(["Start", "Unanswered", "Start"]);
    });

    it("when turned off, also drops pending items from session storage, so a reloaded page sends none of them", () => {
        telemetry = new Telemetry(details);
        telemetry.track("Unanswered");
        sentItems();
        telemetry.track("Waiting");
        expect(sessionStorage.getItem("AI_sentBuffer")).toContain("Unanswered");
        expect(sessionStorage.getItem("AI_buffer")).toContain("Waiting");

        changeConsent(false);
        expect(sessionStorage.getItem("AI_buffer")).toBe("[]");
        expect(sessionStorage.getItem("AI_sentBuffer")).toBe("[]");

        consent = true;
        reloadPage();

        expect(namesOf(sentItems())).toEqual(["Start"]);
    });
});
