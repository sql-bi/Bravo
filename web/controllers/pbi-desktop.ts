/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dispatchable } from '../helpers/dispatchable';
import { host } from '../main';
import { PBIDesktopReport } from '../model/pbi-report';

export class PBIDesktop extends Dispatchable {

    static CheckSeconds = 10
    checkTimeout: number;
    
    reports: PBIDesktopReport[] = [];

    constructor() {
        super();

        this.checkTimeout = window.setInterval(() => {
            this.poll();
        }, PBIDesktop.CheckSeconds * 1000);
        
    }

    poll() {

        if (this.solo) {
            this.reports = [];
            return;
        }

        return host.listReports()
            .then(reports => {
                // Sort reports - order is casually changed
                this.reports = reports.sort((a, b) => a.id.localeCompare(b.id));
                this.trigger("poll");
            }, ignore => {
                // Keep the last known list and don't trigger the event. A failed request doesn't mean that the
                // reports were closed.
            });
    }

    // Returns the current entry of a report, or undefined if the report was closed.
    find(report: PBIDesktopReport): PBIDesktopReport | undefined {
        return this.reports.find(entry => entry.id == report.id);
    }

    destroy() {
        window.clearInterval(this.checkTimeout);
        super.destroy();
    }
}