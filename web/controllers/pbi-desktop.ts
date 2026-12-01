/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { deepEqual } from 'fast-equals';
import { DesktopReportConnectionMode, DesktopReportDetails } from '../generated/bravo';
import { Dispatchable } from '../helpers/dispatchable';
import { host } from '../main';

export class PBIDesktop extends Dispatchable {

    static CheckSeconds = 10
    checkTimeout: number;

    reports: DesktopReportDetails[] = [];

    constructor() {
        super();

        this.checkTimeout = window.setInterval(() => {
            this.poll();
        }, PBIDesktop.CheckSeconds * 1000);

    }

    /**
     * Asks the host for the reports of Power BI Desktop and tells the listeners of "poll" whether the list
     * changed. It asks nothing while nothing listens: only the Connect dialog and a sheet of a report do.
     */
    poll() {

        if (this.solo) {
            this.reports = [];
            return;
        }

        const processReponse = (reports: DesktopReportDetails[]) => {

            // The host returns the reports in no particular order
            reports.sort((a, b) => a.id - b.id);
            const changed = (!deepEqual(reports, this.reports));

            this.reports = reports;
            this.trigger("poll", changed);
        };

        return host.listReports()
            .then(reports => {
                processReponse(reports.filter(report => report.connectionMode != DesktopReportConnectionMode.UnsupportedProcessNotReady));
            })
            .catch(ignore => {
                // A request that failed says nothing about the reports: the list stays as it was, so that the
                // sheet of a report that is still open in Power BI Desktop is not marked as closed
                this.trigger("poll", false);
            });
    }

    destroy() {
        window.clearInterval(this.checkTimeout);
        super.destroy();
    }
}
