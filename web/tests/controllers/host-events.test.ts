/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// main.ts is mocked so that the web UI doesn't start. HostEvents gets the mock logger and notification center, a
// host that returns the reports and semantic models that the test sets, and an app that records what it's asked to
// open. getEvents, the generated client function that HostEvents calls, is mocked too.
vi.mock("../../main", async () => (await import("../main-mock")).createMainMock({
    app: { openReport: vi.fn(), openSemanticModel: vi.fn() },
    host: { listReports: vi.fn(), listSemanticModels: vi.fn() }
}));
vi.mock("../../generated/bravo", async importOriginal => ({
    ...(await importOriginal<typeof import('../../generated/bravo')>()),
    getEvents: vi.fn()
}));

import { HostEvents } from '../../controllers/host-events';
import { HostProblem } from '../../controllers/host-fetch';
import { EventBatch, getEvents, HostEvent, DesktopReportDetails, SemanticModelDetails } from '../../generated/bravo';
import { app, host, logger, notificationCenter } from '../../main';
import { AppError } from '../../model/exceptions';

const address = "http://127.0.0.1:50000";

interface PendingRequest {
    after: number | undefined
    signal: AbortSignal
    answer: (batch: EventBatch) => void
    fail: (error: Error) => void
}

describe("HostEvents", () => {

    let requests: PendingRequest[];
    let hostEvents: HostEvents;

    // The mocked getEvents returns a promise that stays pending, as a long-polling request does, until the test
    // resolves it with `answer` or rejects it with `fail`
    beforeEach(() => {
        vi.useFakeTimers();
        sessionStorage.clear();
        vi.mocked(logger.log).mockReset();
        vi.mocked(logger.logError).mockReset();
        vi.mocked(notificationCenter.add).mockReset();
        vi.mocked(app.openReport).mockReset();
        vi.mocked(host.listReports).mockReset().mockResolvedValue([]);
        vi.mocked(app.openSemanticModel).mockReset();
        vi.mocked(host.listSemanticModels).mockReset().mockResolvedValue([]);

        requests = [];
        vi.mocked(getEvents).mockReset().mockImplementation((params, options) =>
            new Promise<EventBatch>((resolve, reject) => {
                requests.push({ after: params?.after, signal: <AbortSignal>options?.signal, answer: resolve, fail: reject });
            }));
    });

    afterEach(() => {
        hostEvents?.stop();
        vi.useRealTimers();
    });

    function start(hostAddress = address) {
        hostEvents = new HostEvents(hostAddress);
        hostEvents.start();
        return hostEvents;
    }

    // Runs the pending HostEvents promise callbacks and advances the fake timers for its retry delay
    async function elapse(milliseconds = 0) {
        await vi.advanceTimersByTimeAsync(milliseconds);
    }

    function keptCursor() {
        return JSON.parse(sessionStorage.getItem(HostEvents.StorageKey) ?? "null");
    }

    function activation(number: number, serverName?: string, errors: string[] = [], databaseName?: string): HostEvent {
        return { number: number, kind: "Activation", activation: { serverName: serverName, databaseName: databaseName, errors: errors } };
    }

    describe("the next number to request", () => {

        it("is omitted from the first request, so the host returns every event it keeps", async () => {
            start();
            await elapse();

            expect(requests).toHaveLength(1);
            expect(requests[0].after).toBeUndefined();
        });

        it("comes from the last response", async () => {
            start();
            requests[0].answer({ events: [activation(1), activation(2)], next: 2 });
            await elapse();

            expect(requests).toHaveLength(2);
            expect(requests[1].after).toBe(2);
        });

        it("is stored with the host's address after a response's events are handled", async () => {
            start();
            requests[0].answer({ events: [activation(1)], next: 1 });
            await elapse();

            expect(keptCursor()).toEqual({ address: address, next: 1 });
        });

        it("isn't stored until a request gets a response", async () => {
            start();
            await elapse();

            expect(sessionStorage.getItem(HostEvents.StorageKey)).toBeNull();
        });

        it("is restored when a page from the same host reloads", async () => {
            sessionStorage.setItem(HostEvents.StorageKey, JSON.stringify({ address: address, next: 7 }));

            start();
            await elapse();

            expect(requests[0].after).toBe(7);
        });

        it("starts from the beginning for a page from another host", async () => {
            sessionStorage.setItem(HostEvents.StorageKey, JSON.stringify({ address: address, next: 7 }));

            start("http://127.0.0.1:50001");
            await elapse();

            expect(requests[0].after).toBeUndefined();
        });

        it.each([
            ["text that is not JSON", "{ not json"],
            ["a number below one", JSON.stringify({ address: address, next: 0 })],
            ["a number with decimals", JSON.stringify({ address: address, next: 1.5 })],
            ["no number", JSON.stringify({ address: address })],
            ["null", "null"],
        ])("starts from the beginning when session storage holds %s", async (_, kept) => {
            sessionStorage.setItem(HostEvents.StorageKey, kept);

            start();
            await elapse();

            expect(requests[0].after).toBeUndefined();
        });
    });

    describe("after an error", () => {

        it("waits one second, then twice as long each time, up to thirty seconds", async () => {
            const waits: number[] = [];
            start();

            for (let failure = 1; failure <= 7; failure++) {
                requests[failure - 1].fail(new Error("The host is busy."));
                await elapse();

                // Advance one second at a time until HostEvents sends the next request, so `seconds` is the
                // retry delay
                let seconds = 0;
                while (requests.length == failure && seconds < 60) {
                    await elapse(1000);
                    seconds++;
                }
                waits.push(seconds);
            }

            expect(waits).toEqual([1, 2, 4, 8, 16, 30, 30]);
        });

        it("requests the same number again, so no event is skipped", async () => {
            start();
            requests[0].answer({ events: [], next: 5 });
            await elapse();

            requests[1].fail(new Error("The host is busy."));
            await elapse(1000);

            expect(requests[2].after).toBe(5);
        });

        it("goes back to waiting one second after a request gets a response", async () => {
            start();
            requests[0].fail(new Error("The host is busy."));
            await elapse(1000);
            requests[1].fail(new Error("The host is busy."));
            await elapse(2000);
            requests[2].answer({ events: [], next: 1 });
            await elapse();

            requests[3].fail(new Error("The host is busy."));
            await elapse(999);
            expect(requests).toHaveLength(4);
            await elapse(1);

            expect(requests).toHaveLength(5);
        });
    });

    describe("start and stop", () => {

        it("stopping aborts the request pending in the host and sends no more requests", async () => {
            start();
            await elapse();

            hostEvents.stop();
            requests[0].fail(new DOMException("The request was aborted.", "AbortError"));
            await elapse(60000);

            expect(requests[0].signal.aborted).toBe(true);
            expect(requests).toHaveLength(1);
        });

        it("stopping ends the wait after an error and sends no more requests", async () => {
            start();
            requests[0].fail(new Error("The host is busy."));
            await elapse(500);

            hostEvents.stop();
            await elapse(60000);

            expect(requests).toHaveLength(1);
        });

        it("stops when the page goes away", async () => {
            start();
            await elapse();

            window.dispatchEvent(new Event("pagehide"));

            expect(requests[0].signal.aborted).toBe(true);
        });

        it("starts only once", async () => {
            start();
            hostEvents.start();
            await elapse();

            expect(requests).toHaveLength(1);
        });
    });

    describe("an activation", () => {

        it("with no server and no errors leaves nothing in the diagnostic log", async () => {
            start();
            requests[0].answer({ events: [activation(1)], next: 1 });
            await elapse();

            expect(logger.log).not.toHaveBeenCalled();
        });

        it("with a server is logged with its details", async () => {
            const event = activation(1, "localhost:12345");
            start();
            requests[0].answer({ events: [event], next: 1 });
            await elapse();

            expect(logger.log).toHaveBeenCalledTimes(1);
            expect(vi.mocked(logger.log).mock.calls[0].slice(0, 2)).toEqual(["Activation", { content: event.activation }]);
        });

        // The report's document then has the same id as when the report is opened from the Connect dialog
        it("with a report's server opens the listed report on that server, with the listed database", async () => {
            const listed: DesktopReportDetails[] = [
                { id: 100, reportName: "Budget", serverName: "localhost:50000", databaseName: "7d8e9f", connectionMode: "Supported" },
                { id: 9188, reportName: "Sales", serverName: "localhost:12345", databaseName: "4d5e6f", connectionMode: "Supported" }
            ];
            vi.mocked(host.listReports).mockResolvedValue(listed);
            start();
            requests[0].answer({ events: [activation(1, "LOCALHOST:12345", [], "0a1b2c")], next: 1 });
            await elapse();

            expect(app.openReport).toHaveBeenCalledTimes(1);
            expect(app.openReport).toHaveBeenCalledWith(listed[1]);
        });

        it("with a server that no listed report uses opens a report named after the server", async () => {
            start();
            requests[0].answer({ events: [activation(1, "localhost:12345", [], "0a1b2c")], next: 1 });
            await elapse();

            expect(app.openReport).toHaveBeenCalledWith({
                reportName: "localhost:12345",
                serverName: "localhost:12345",
                databaseName: "0a1b2c",
                connectionMode: "Supported"
            });
        });

        it("opens its report even when the list can't be read, and logs the failure", async () => {
            const failure = new Error("The host does not answer.");
            vi.mocked(host.listReports).mockRejectedValue(failure);
            start();
            requests[0].answer({ events: [activation(1, "localhost:12345", [], "0a1b2c")], next: 1 });
            await elapse();

            expect(logger.logError).toHaveBeenCalledWith(failure);
            expect(vi.mocked(app.openReport).mock.calls[0][0].serverName).toBe("localhost:12345");
        });

        it.each(["powerbi://api.powerbi.com/v1.0/myorg/Sales", "pbiazure://api.powerbi.com", "pbidedicated://cluster.pbidedicated.windows.net/webapi/capacities/1",
            "asazure://westeurope.asazure.windows.net/sales", "link://friendlyname.bravo.test/", " pbiazure://api.powerbi.com"])(
            "with a service server is logged but opens no report: %s", async server => {
                start();
                requests[0].answer({ events: [activation(1, server, [], "8f3c1d2e-0001")], next: 1 });
                await elapse();

                expect(logger.log).toHaveBeenCalledTimes(1);
                expect(host.listReports).not.toHaveBeenCalled();
                expect(app.openReport).not.toHaveBeenCalled();
            });

        // The sheet shows the listed model's name
        it("with a Power BI service server opens the listed semantic model whose ID matches --database", async () => {
            const listed: SemanticModelDetails[] = [
                { id: "8f3c1d2e-0002", name: "Budget", endorsement: "None", connectionMode: "Supported" },
                { id: "8F3C1D2E-0001", name: "Sales", workspaceName: "Finance", endorsement: "Certified", connectionMode: "Supported" }
            ];
            vi.mocked(host.listSemanticModels).mockResolvedValue(listed);
            start();
            requests[0].answer({ events: [activation(1, "pbiazure://api.powerbi.com", [], "8f3c1d2e-0001")], next: 1 });
            await elapse();

            expect(app.openSemanticModel).toHaveBeenCalledTimes(1);
            expect(app.openSemanticModel).toHaveBeenCalledWith(listed[1]);
        });

        it("with a --database that matches no listed model opens a placeholder model with only that ID", async () => {
            start();
            requests[0].answer({ events: [activation(1, "pbiazure://api.powerbi.com", [], "8f3c1d2e-0001")], next: 1 });
            await elapse();

            expect(app.openSemanticModel).toHaveBeenCalledWith({ id: "8f3c1d2e-0001", name: "", endorsement: "None", connectionMode: "Supported" });
        });

        // The document then shows why the model can't be read
        it("with a Power BI service server still opens the model when the list request fails, and logs the error", async () => {
            const failure = new Error("The Power BI service did not answer.");
            vi.mocked(host.listSemanticModels).mockRejectedValue(failure);
            start();
            requests[0].answer({ events: [activation(1, "pbiazure://api.powerbi.com", [], "8f3c1d2e-0001")], next: 1 });
            await elapse();

            expect(logger.logError).toHaveBeenCalledWith(failure);
            expect(vi.mocked(app.openSemanticModel).mock.calls[0][0].id).toBe("8f3c1d2e-0001");
        });

        // The document would immediately prompt again
        it("with a Power BI service server opens nothing when the user doesn't sign in", async () => {
            const problem = new HostProblem(409, { status: 409, code: "SignInRequired" });
            vi.mocked(host.listSemanticModels).mockRejectedValue(AppError.InitFromHostProblem(problem));
            start();
            requests[0].answer({ events: [activation(1, "pbiazure://api.powerbi.com", [], "8f3c1d2e-0001")], next: 1 });
            await elapse();

            expect(logger.logError).toHaveBeenCalledOnce();
            expect(app.openSemanticModel).not.toHaveBeenCalled();
        });

        it("with a Power BI service server and no --database opens nothing", async () => {
            start();
            requests[0].answer({ events: [activation(1, "pbiazure://api.powerbi.com", [])], next: 1 });
            await elapse();

            expect(host.listSemanticModels).not.toHaveBeenCalled();
            expect(app.openSemanticModel).not.toHaveBeenCalled();
        });

        it("with command-line errors opens no report", async () => {
            start();
            requests[0].answer({ events: [activation(1, "localhost:12345", ["Unrecognized argument '--port'."])], next: 1 });
            await elapse();

            expect(app.openReport).not.toHaveBeenCalled();
        });

        it("with command-line errors is logged as an error at any diagnostic level", async () => {
            const event = activation(1, "localhost:12345", ["Unrecognized argument '--port'."]);
            start();
            requests[0].answer({ events: [event], next: 1 });
            await elapse();

            const [name, content, , , className, forceLogging] = vi.mocked(logger.log).mock.calls[0];
            expect(name).toBe("Activation: the command line has errors");
            expect(content).toEqual({ content: event.activation });
            expect([className, forceLogging]).toEqual(["errorMessage", true]);
        });

        it("that the page fails to handle doesn't stop the next events from being read", async () => {
            vi.spyOn(console, "error").mockImplementation(() => {});
            vi.mocked(logger.log).mockImplementationOnce(() => { throw new Error("The log is broken."); });
            start();
            requests[0].answer({ events: [activation(1, "first"), activation(2, "second")], next: 2 });
            await elapse();

            expect(logger.log).toHaveBeenCalledTimes(2);
            expect(requests[1].after).toBe(2);
        });
    });

    describe("settings that the host couldn't read", () => {

        it("are reported to the user in a notification and logged as an error at any diagnostic level", async () => {
            start();
            requests[0].answer({ events: [{ number: 1, kind: "SettingsReadFailed" }], next: 1 });
            await elapse();

            expect(notificationCenter.add).toHaveBeenCalledTimes(1);
            const [notification] = vi.mocked(notificationCenter.add).mock.calls[0];
            expect(notification.message).toBe("Unable to read the settings: the default ones are used.");
            const [name, , , , className, forceLogging] = vi.mocked(logger.log).mock.calls[0];
            expect(name).toBe("Settings: the file cannot be read");
            expect([className, forceLogging]).toEqual(["errorMessage", true]);
        });
    });
});
