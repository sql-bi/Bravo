/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// main.ts is mocked, so the web UI does not start: PBIDesktop gets a host whose list of reports the test gives
vi.mock("../../main", async () => (await import("../main-mock")).createMainMock({
    host: { listReports: vi.fn() }
}));

import { PBIDesktop } from '../../controllers/pbi-desktop';
import { HostProblem } from '../../controllers/host-fetch';
import { DesktopReportConnectionMode, DesktopReportDetails, ProblemDetails } from '../../generated/bravo';
import { host } from '../../main';
import { AppError } from '../../model/exceptions';
import en from '../../model/i18n/en';
import { strings } from '../../model/strings';

const report: DesktopReportDetails = { id: 100, reportName: "Sales", serverName: "localhost:51000", connectionMode: DesktopReportConnectionMode.Supported };

// The error with which host.listReports fails when Windows does not list the processes
function listFailed() {
    const problem = <ProblemDetails>{ status: 409, code: "DesktopReportsListFailed", detail: "Windows did not list the processes or the TCP listeners." };
    return AppError.InitFromHostProblem(new HostProblem(409, problem));
}

describe("PBIDesktop", () => {

    let pbiDesktop: PBIDesktop;
    let changes: boolean[];

    beforeEach(() => {
        vi.mocked(host.listReports).mockReset();
        pbiDesktop = new PBIDesktop();
        changes = [];
        pbiDesktop.on("poll", (changed: boolean) => changes.push(changed));
    });

    afterEach(() => {
        pbiDesktop.destroy();
    });

    // The sheet of a report that is still open in Power BI Desktop must not be marked as closed
    it("keeps the reports of the last list when a request fails, and tells the error as a change", async () => {
        const failure = listFailed();
        vi.mocked(host.listReports).mockResolvedValueOnce([report]).mockRejectedValueOnce(failure);

        await pbiDesktop.poll();
        await pbiDesktop.poll();

        expect(pbiDesktop.reports).toEqual([report]);
        expect(pbiDesktop.error).toBe(failure);
        expect(pbiDesktop.error.message).toBe(en.strings[strings.errorDesktopReportsListFailed]);
        expect(changes).toEqual([true, true]);
    });

    it("tells the same error of a second request as no change", async () => {
        vi.mocked(host.listReports).mockRejectedValueOnce(listFailed()).mockRejectedValueOnce(listFailed());

        await pbiDesktop.poll();
        await pbiDesktop.poll();

        expect(changes).toEqual([true, false]);
    });

    it("forgets the error when a request lists the reports, and tells it as a change also for the same list", async () => {
        vi.mocked(host.listReports).mockRejectedValueOnce(listFailed()).mockResolvedValueOnce([]);

        await pbiDesktop.poll();
        await pbiDesktop.poll();

        expect(pbiDesktop.error).toBeNull();
        expect(pbiDesktop.reports).toEqual([]);
        expect(changes).toEqual([true, true]);
    });
});
