/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// main.ts is mocked so that the web UI doesn't start. PBIDesktop gets a host that returns the reports the test sets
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

// Creates the error that host.listReports fails with when Windows doesn't list the processes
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
    it("keeps the last listed reports when a request fails, and treats the error as a change", async () => {
        const failure = listFailed();
        vi.mocked(host.listReports).mockResolvedValueOnce([report]).mockRejectedValueOnce(failure);

        await pbiDesktop.poll();
        await pbiDesktop.poll();

        expect(pbiDesktop.reports).toEqual([report]);
        expect(pbiDesktop.error).toBe(failure);
        expect(pbiDesktop.error.message).toBe(en.strings[strings.errorDesktopReportsListFailed]);
        expect(changes).toEqual([true, true]);
    });

    it("doesn't treat the same error from a second request as a change", async () => {
        vi.mocked(host.listReports).mockRejectedValueOnce(listFailed()).mockRejectedValueOnce(listFailed());

        await pbiDesktop.poll();
        await pbiDesktop.poll();

        expect(changes).toEqual([true, false]);
    });

    it("clears the error when a request lists the reports, and treats that as a change even if the list is the same", async () => {
        vi.mocked(host.listReports).mockRejectedValueOnce(listFailed()).mockResolvedValueOnce([]);

        await pbiDesktop.poll();
        await pbiDesktop.poll();

        expect(pbiDesktop.error).toBeNull();
        expect(pbiDesktop.reports).toEqual([]);
        expect(changes).toEqual([true, true]);
    });
});
