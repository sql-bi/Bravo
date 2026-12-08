/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock("../../main", async () => (await import("../main-mock")).createMainMock());

import { HostProblem } from '../../controllers/host-fetch';
import { ProblemCode, ProblemDetails } from '../../generated/bravo';
import { telemetry } from '../../main';
import { AppError, AppErrorType, AppProblem } from '../../model/exceptions';
import en from '../../model/i18n/en';
import { problemTexts } from '../../model/problem-texts';
import { strings } from '../../model/strings';

const english = (text: strings) => en.strings[text];

function problem(status: number, code: string, more: Partial<ProblemDetails> = {}) {
    return new HostProblem(status, <ProblemDetails>{ status: status, title: "A title of the standard", code: code, ...more });
}

describe("AppError", () => {

    beforeEach(() => {
        telemetry.enabled = false;
        vi.mocked(telemetry.trackError).mockReset();
    });

    describe("from a host error response", () => {

        it.each(Object.values(ProblemCode))("has the text for code %s, not the response title", code => {
            const error = AppError.InitFromHostProblem(problem(400, code));

            expect(error.message).toBe(english(problemTexts[code]));
        });

        it("has the status as its code, plus the detail and the trace ID", () => {
            const error = AppError.InitFromHostProblem(problem(500, "Unexpected", { detail: "What the host says.", traceId: "00-abc-def-00" }));

            expect(error.type).toBe(AppErrorType.Response);
            expect(error.code).toBe(500);
            expect([error.details, error.traceId]).toEqual(["What the host says.", "00-abc-def-00"]);
        });

        it("isn't treated as a missing sign-in when the API token is rejected", () => {
            const error = AppError.InitFromHostProblem(problem(401, "Unauthorized"));

            expect(error.type).toBe(AppErrorType.Response);
            expect(error.message).toBe(english(strings.errorNotAuthorized));
        });

        // NotFound stands for any code in the ProblemCode list, because AppError.InitFromHostProblem handles
        // every listed code in a 409 response the same way
        it("is shown by its code when a use case anticipates it", () => {
            const error = AppError.InitFromHostProblem(problem(409, "NotFound", { detail: "The model was changed by another program." }));

            expect(error.type).toBe(AppErrorType.Managed);
            expect(error.code).toBe("NotFound");
            expect(error.details).toBe("The model was changed by another program.");
        });

        it("still has a message for a code the page doesn't know", () => {
            const error = AppError.InitFromHostProblem(problem(409, "CodeOfAnotherVersion", { traceId: "00-abc-def-00" }));

            expect(error.type).toBe(AppErrorType.Response);
            expect(error.code).toBe(409);
            expect([error.message, error.traceId]).toEqual([english(strings.errorUnspecified), "00-abc-def-00"]);
        });

        it("still has a message when the response isn't a host problem", () => {
            const error = AppError.InitFromHostProblem(new HostProblem(502));

            expect(error.type).toBe(AppErrorType.Response);
            expect(error.code).toBe(502);
            expect(error.message).toBe(english(strings.errorUnspecified));
        });
    });

    describe("from a failed call", () => {

        it("is built from the error response", () => {
            const error = AppError.InitFromCallError(problem(404, "NotFound"));

            expect(error.code).toBe(404);
            expect(error.message).toBe(english(strings.errorNotFound));
        });

        it("says that the request was aborted", () => {
            const error = AppError.InitFromCallError(new DOMException("The user aborted a request.", "AbortError"));

            expect(error.type).toBe(AppErrorType.Abort);
            expect(error.requestAborted).toBe(true);
            expect(error.message).toBe(english(strings.errorAborted));
        });

        it("keeps the browser's message when the host doesn't respond", () => {
            const error = AppError.InitFromCallError(new TypeError("Failed to fetch"));

            expect(error.type).toBe(AppErrorType.Response);
            expect(error.requestAborted).toBe(false);
            expect(error.message).toBe("Failed to fetch.");
        });
    });

    describe("raised by the web UI itself", () => {

        it("has the text for its code", () => {
            const error = AppError.InitFromProblemCode(AppProblem.ConnectionUnsupported, null, "The details.");

            expect(error.type).toBe(AppErrorType.Managed);
            expect(error.code).toBe(AppProblem.ConnectionUnsupported);
            expect([error.message, error.details]).toEqual([english(strings.errorConnectionUnsupported), "The details."]);
        });

        it("has the caller's message when there is one", () => {
            const error = AppError.InitFromProblemCode(AppProblem.TOMDatabaseUpdateErrorMeasure, "Two measures contain errors.");

            expect(error.message).toBe("Two measures contain errors.");
        });

        it("has no code when it says a feature isn't available yet", () => {
            const error = AppError.InitFromNotAvailable();

            expect(error.type).toBe(AppErrorType.Generic);
            expect(error.code).toBeUndefined();
            expect(error.message).toBe(english(strings.errorNotAvailable));
        });

        it.each([
            [401, AppErrorType.Auth, strings.errorNotAuthorized],
            [418, AppErrorType.Abort, strings.errorAborted],
            [408, AppErrorType.Abort, strings.errorTimeout],
        ])("has the type and text for status %i", (status, type, text) => {
            const error = AppError.InitFromResponseStatus(status);

            expect(error.type).toBe(type);
            expect(error.code).toBe(status);
            expect(error.message).toBe(english(text));
        });

        it("tells an aborted request apart from one that timed out", () => {
            const aborted = AppError.InitFromResponseStatus(418);
            const late = AppError.InitFromResponseStatus(408);

            expect([aborted.requestAborted, aborted.requestTimedout]).toEqual([true, false]);
            expect([late.requestAborted, late.requestTimedout]).toEqual([false, true]);
        });

        it("ends an error message with a period, and provides a message when there is none", () => {
            expect(AppError.InitFromString("Path not found").message).toBe("Path not found.");
            expect(AppError.InitFromError(new Error("It broke.")).message).toBe("It broke.");
            expect(AppError.InitFromResponseStatus(500).message).toBe(english(strings.errorUnspecified));
        });

        it("is reported to telemetry with a trace ID when it's a defect and telemetry is on", () => {
            telemetry.enabled = true;

            const error = AppError.InitFromResponseStatus(500, "It broke.");

            expect(error.traceId).toBeTruthy();
            expect(telemetry.trackError).toHaveBeenCalledWith({ status: 500, title: "It broke.", traceId: error.traceId });
        });

        it.each([
            ["the telemetry is off", false, 500],
            ["the status is not a defect", true, 418],
        ])("isn't reported to telemetry when %s", (_, enabled, status) => {
            telemetry.enabled = enabled;

            const error = AppError.InitFromResponseStatus(status, null);

            expect(error.traceId).toBeUndefined();
            expect(telemetry.trackError).not.toHaveBeenCalled();
        });
    });

    describe("as text", () => {

        it("includes the response status, or the code of an anticipated error", () => {
            const answer = AppError.InitFromHostProblem(problem(500, "Unexpected"));
            const foreseen = AppError.InitFromHostProblem(problem(409, "NotFound"));

            expect(answer.toString(false, false, false)).toBe(`Error HTTP/500: ${english(strings.errorUnhandled)}`);
            expect(foreseen.toString(false, false, false)).toBe(`Error NotFound: ${english(strings.errorNotFound)}`);
        });

        it("includes the detail, the trace ID and the application version", () => {
            const error = AppError.InitFromHostProblem(problem(500, "Unexpected", { detail: "What the host says.", traceId: "00-abc-def-00" }));

            expect(error.toString().split("\n").slice(1)).toEqual(["What the host says.", "Trace Id: 00-abc-def-00", "Version: 1.2.3"]);
        });

        it("has no code when the error has none", () => {
            expect(AppError.InitFromNotAvailable().toString(false, false, false)).toBe(`Error: ${english(strings.errorNotAvailable)}`);
        });
    });
});
