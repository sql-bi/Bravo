/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

export class Debug {
    
    enabled: boolean;

    constructor(enabled: boolean) {
        this.enabled = enabled;

        if (!enabled) {
            // Disable logs
            console.group = 
            console.groupCollapsed = 
            console.groupEnd =
            console.log = 
            console.warn = 
            console.error = 
            function() {};
        } 
    }

    /** Logs a telemetry item to the console in a development build. The item is still sent. */
    logTelemetry(action: string, data: any, props?: any) {
        if (!this.enabled) return;

        console.log("Telemetry", action, data, props);
    }
}