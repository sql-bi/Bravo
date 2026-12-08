/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { deepEqual } from 'fast-equals';
import { DesktopReportConnectionMode, DesktopReportDetails } from '../generated/bravo';
import { Dispatchable } from '../helpers/dispatchable';
import { host } from '../main';
import { AppError } from '../model/exceptions';

export class PBIDesktop extends Dispatchable {

    static CheckSeconds = 10
    checkTimeout: number;

    reports: DesktopReportDetails[] = [];

    /** The error from the last request, or null if the last request succeeded. */
    error: AppError = null;
    request: Promise<void>;

    constructor() {
        super();

        this.checkTimeout = window.setInterval(() => {
            this.poll();
        }, PBIDesktop.CheckSeconds * 1000);

    }

    /**
     * Calls host.listReports() and triggers the "poll" event with `changed`, which is true when the list or the
     * error changed. Sends no request while the event has no listeners (the Connect tab for reports and a report
     * sheet), and never has more than one pending request.
     */
    poll() {

        if (this.solo) {
            this.reports = [];
            this.error = null;
            return;
        }

        if (!this.request) {
            this.request = host.listReports()
                .then(listed => {

                    // The host returns the reports unordered
                    const reports = listed.filter(report => report.connectionMode != DesktopReportConnectionMode.UnsupportedProcessNotReady);
                    reports.sort((a, b) => a.id - b.id);
                    const changed = (this.error !== null || !deepEqual(reports, this.reports));

                    this.request = null;
                    this.reports = reports;
                    this.error = null;
                    this.trigger("poll", changed);

                }, (error: AppError) => {

                    // Keep the list, because otherwise a failure would mark the sheets of open reports as orphaned.
                    // A new error counts as a change, so that the Connect tab shows it instead of the list
                    const changed = (this.error?.message !== error.message);

                    this.request = null;
                    this.error = error;
                    this.trigger("poll", changed);
                });
        }

        return this.request;
    }

    destroy() {
        window.clearInterval(this.checkTimeout);
        super.destroy();
    }
}
