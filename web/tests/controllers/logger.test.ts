/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// main.ts is mocked so that the web UI doesn't start. host.getLog is a mock, and each test sets the log records
// that it returns.
vi.mock("../../main", async () => (await import("../main-mock")).createMainMock({ host: { getLog: vi.fn() } }));

import { Logger, LogMessage } from '../../controllers/logger';
import { DiagnosticLevel, LogBatch, LogRecord } from '../../generated/bravo';
import { app, host, optionsController } from '../../main';

const traceId = "4bf92f3577b34da6a3ce929d0e0e4736";

function record(number: number, parts: Partial<LogRecord> = {}): LogRecord {
    return {
        number: number,
        time: "2026-11-22T09:30:15.123+00:00",
        level: "Information",
        category: "Bravo.Desktop.Hosting.BravoApplication",
        eventId: 1,
        message: `Record ${ number }.`,
        ...parts
    };
}

function records(first: number, last: number) {
    return Array.from({ length: last - first + 1 }, (_, i) => record(first + i));
}

describe("Logger", () => {

    // The diagnostic levels are names, not numbers, so comparing two values doesn't order them. This table
    // states which user level includes which message level.
    it.each([
        ["Basic", "Basic", true],
        ["Basic", "Verbose", true],
        ["Verbose", "Verbose", true],
        ["Verbose", "Basic", false],
        ["Basic", "None", false],
        ["Verbose", "None", false],
    ])("logs a %s message when the diagnostic level is %s: %s", (level, levelOfTheUser, logged) => {
        optionsController.options.diagnosticLevel = <DiagnosticLevel>levelOfTheUser;

        expect(Logger.LevelMatch(<DiagnosticLevel>level)).toBe(logged);
    });

    describe("host records", () => {

        let logger: Logger;

        beforeEach(() => {
            vi.useFakeTimers();
            optionsController.options.diagnosticLevel = DiagnosticLevel.Basic;
            logger = new Logger(false);
            logger.enabled = true;
        });

        afterEach(() => {
            logger.enabled = false;
            vi.useRealTimers();
        });

        function hostAnswers(batch: LogBatch) {
            vi.mocked(host.getLog).mockReset().mockResolvedValue(batch);
        }

        function shown(): LogMessage[] {
            return Object.values(logger.logs);
        }

        it("show a warning as a problem, named by its category and event, with its trace ID", async () => {
            hostAnswers({ records: [record(1, { level: "Warning", category: "Bravo.Api.Problems.BravoExceptionHandler", eventName: "RequestFailed", traceId: traceId })], next: 1 });

            await logger.check();

            const [message] = shown();
            expect([message.name, message.className]).toEqual(["[HOST] BravoExceptionHandler.RequestFailed", "errorMessage"]);
            expect(message.objs).toEqual([{ Message: "Record 1.", TraceId: traceId }]);
        });

        it("show Information records only at the Verbose level", async () => {
            hostAnswers({ records: [record(1)], next: 1 });

            await logger.check();

            expect(shown()).toEqual([]);
        });

        it("are requested after the last one read", async () => {
            hostAnswers({ records: [record(1), record(2)], next: 2 });
            await logger.check();

            await logger.check();

            expect(vi.mocked(host.getLog).mock.calls).toEqual([[0], [2]]);
        });

        it("that the host has dropped are counted", async () => {
            hostAnswers({ records: [record(41, { level: "Error" })], next: 41 });

            await logger.check();

            expect(shown().map(message => message.name)).toEqual([
                "[HOST] 40 earlier messages are not shown",
                "[HOST] BravoApplication"
            ]);
        });

        it("beyond the pane's limit are counted, and the newest are shown", async () => {
            optionsController.options.diagnosticLevel = DiagnosticLevel.Verbose;
            hostAnswers({ records: records(1, Logger.MaxMessages + 10), next: Logger.MaxMessages + 10 });

            await logger.check();

            const messages = shown();
            expect(messages[0].name).toBe("[HOST] 10 earlier messages are not shown");
            expect(messages[1].objs).toEqual([{ Message: "Record 11." }]);
            expect(messages[messages.length - 1].objs).toEqual([{ Message: `Record ${ Logger.MaxMessages + 10 }.` }]);
        });

        it("hidden by the diagnostic level aren't counted", async () => {
            hostAnswers({ records: records(1, Logger.MaxMessages + 10), next: Logger.MaxMessages + 10 });

            await logger.check();

            expect(shown()).toEqual([]);
        });
    });

    // Uncaught errors and unhandled promise rejections in the web UI are shown at every diagnostic level,
    // including None
    describe("page errors", () => {

        let logger: Logger;

        beforeEach(() => {
            optionsController.options.diagnosticLevel = DiagnosticLevel.None;
            logger = new Logger(false);
        });

        it("that nothing catches are shown with their stack trace", () => {
            const error = new Error("It failed.");

            window.dispatchEvent(new ErrorEvent("error", { error: error, message: error.message }));

            const [message] = Object.values(logger.logs);
            expect(message.name).toContain("It failed.");
            expect(message.className).toBe("errorMessage");
            expect(message.objs).toEqual([{ Message: "It failed.", Stack: error.stack }]);
        });

        it("from unhandled promise rejections are shown with their reason", () => {
            window.dispatchEvent(Object.assign(new Event("unhandledrejection"), { reason: "Rejected." }));

            const [message] = Object.values(logger.logs);
            expect(message.objs).toEqual([{ Message: "Rejected." }]);
        });
    });

    // The same form, with the same fields, as the Report on GitHub button of the unhandled exception dialog
    describe("the link to the bug report form", () => {

        it("fills in the version, the problem and the logs, each one encoded", () => {
            vi.spyOn(app.currentVersion, "toString").mockReturnValue("1.1.0-preview.3+5ebf9429");

            const url = Logger.GithubIssueUrl("It failed.", `Trace ID: ${traceId} & more`);

            expect(url).toBe("https://github.com/sql-bi/Bravo/issues/new?labels=bug%2Cuntriaged&template=bug_report.yml"
                + "&application-version=1.1.0-preview.3%2B5ebf9429&describe-problem=It%20failed."
                + `&logs=Trace%20ID%3A%20${traceId}%20%26%20more`);
        });
    });
});
