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

    /** Why the last request failed, or null if it listed the reports. */
    error: AppError = null;
    request: Promise<void>;

    constructor() {
        super();

        this.checkTimeout = window.setInterval(() => {
            this.poll();
        }, PBIDesktop.CheckSeconds * 1000);

    }

    /**
     * Asks the host for the reports of Power BI Desktop and tells the listeners of "poll" whether the list, or
     * the error of the request, changed. It asks nothing while nothing listens: the listeners are the tab of the Connect dialog that
     * lists the reports, and the sheet of a report. While a request is pending it sends no other one.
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

                    // The host returns the reports in no particular order
                    const reports = listed.filter(report => report.connectionMode != DesktopReportConnectionMode.UnsupportedProcessNotReady);
                    reports.sort((a, b) => a.id - b.id);
                    const changed = (this.error !== null || !deepEqual(reports, this.reports));

                    this.request = null;
                    this.reports = reports;
                    this.error = null;
                    this.trigger("poll", changed);

                }, (error: AppError) => {

                    // A request that failed says nothing about the reports: the list stays as it was, so that
                    // the sheet of a report that is still open in Power BI Desktop is not marked as closed. A new
                    // error counts as a change, so that the tab of the Connect dialog shows it in place of the list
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
