/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ActivationEvent, DiagnosticLevel, getEvents, HostEvent, DesktopReportConnectionMode, DesktopReportDetails, ProblemCode, SemanticModelConnectionMode, SemanticModelDetails, SemanticModelEndorsement } from '../generated/bravo';
import { app, host, logger, notificationCenter } from '../main';
import { AppError } from '../model/exceptions';
import { findSemanticModel } from '../model/semantic-model';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { Notify } from './notifications';

interface EventCursor {
    address: string
    next: number
}

/**
 * Reads the host events by long polling GET /events, one request at a time. The host holds a request until it
 * publishes an event, or responds with no events after its long-polling timeout. The next request asks for the
 * events after the last number read. The web UI has no WebView2 message channel with the host: everything that
 * the host tells it arrives as an event.
 */
export class HostEvents {

    static StorageKey = "bravo-host-events";
    static FirstRetrySeconds = 1;
    static MaxRetrySeconds = 30;

    // Server name prefixes of the Power BI service and Azure Analysis Services. Power BI Desktop passes such a
    // server in --server for a report with a live connection, whose model is a semantic model of the service,
    // not a report. The host has the same list and refuses a tabular session when a report names such a server
    // (DesktopReportDataSource in src/Bravo.Platform.Windows/PowerBI/Desktop)
    static ServiceSchemes = ["powerbi://", "pbiazure://", "asazure://"];

    address: string;
    next: number;
    controller = new AbortController();
    started = false;

    /**
     * @param address The base URL of the host API. Every host process numbers its events from 1, so the number
     * to ask for next is stored together with the base URL that it belongs to.
     */
    constructor(address: string) {
        this.address = address;
        this.next = this.loadNext();

        // Abort the pending request when the page is unloaded, so that no long-polling request stays open in the
        // host
        window.addEventListener("pagehide", () => this.stop());
    }

    start() {
        if (this.started) return;
        this.started = true;

        this.read();
    }

    stop() {
        this.controller.abort();
    }

    async read() {

        let retrySeconds = HostEvents.FirstRetrySeconds;
        const signal = this.controller.signal;

        while (!signal.aborted) {
            try {
                // Without "after" the host returns every event that it still holds, so a web UI that starts also
                // reads the events published before it was ready
                const batch = await getEvents(this.next ? { after: this.next } : {}, { signal: signal });

                batch.events.forEach(event => this.dispatch(event));

                // The next number is saved only after the events were dispatched: no event is skipped if the page
                // is unloaded in between, and a reloaded page does not read the dispatched events again
                this.next = batch.next;
                this.saveNext();
                retrySeconds = HostEvents.FirstRetrySeconds;

            } catch (error) {
                if (signal.aborted) return;

                // The host may be busy or may have exited. Retry with exponential backoff, from FirstRetrySeconds
                // up to MaxRetrySeconds
                await this.wait(retrySeconds, signal);
                retrySeconds = Math.min(retrySeconds * 2, HostEvents.MaxRetrySeconds);
            }
        }
    }

    dispatch(event: HostEvent) {
        try {
            if (event.kind == "Activation" && event.activation)
                this.activated(event.activation);
            else if (event.kind == "SettingsReadFailed")
                this.settingsReadFailed();
        } catch (error) {
            // An exception in the handler of one event must not stop the polling loop
            console.error(error);
        }
    }

    /**
     * Handles an Activation event. The host publishes one for each start of the application, the first one
     * included. An event without serverName needs no action. With serverName, Power BI Desktop started the
     * application as an external tool: the activation is logged and its report is opened, or its semantic model
     * if the server is a Power BI service server.
     */
    activated(activation: ActivationEvent) {

        if (activation.errors.length) {
            logger.log("Activation: the command line has errors", { content: activation }, DiagnosticLevel.Basic, 0, "errorMessage", true);
        } else if (activation.serverName) {
            logger.log("Activation", { content: activation });

            const server = activation.serverName.toLowerCase();
            if (!HostEvents.ServiceSchemes.some(scheme => server.startsWith(scheme)))
                this.openReport(activation.serverName, activation.databaseName);
            else if (activation.databaseName)
                this.openSemanticModel(activation.databaseName);
        }
    }

    /**
     * Opens the report whose Analysis Services engine is `serverName`, such as localhost:51000. A report that
     * host.listReports() has is opened as the list gives it, with the database that its engine holds now and
     * not the one of --database: its document then has the id (Doc.getId) of the same report opened from the
     * Connect dialog. When the list fails or does not contain the server, the report opens under the server
     * name with the database of --database: the local engine of a report with a live connection holds no
     * model, and its server is the remote one that Power BI Desktop named.
     */
    async openReport(serverName: string, databaseName?: string) {

        let reports: DesktopReportDetails[] = [];
        try {
            reports = await host.listReports();
        } catch (error) {
            logger.logError(error);
        }

        const listed = reports.find(report => report.serverName?.toLowerCase() == serverName.toLowerCase());
        const report = listed ?? {
            reportName: serverName,
            serverName: serverName,
            databaseName: databaseName,
            connectionMode: DesktopReportConnectionMode.Supported
        };

        app.openReport(report);
    }

    /**
     * Opens the semantic model behind a report with a live connection to the Power BI service. Power BI Desktop
     * passes the service-assigned model ID in --database, which matches the `id` of a model returned by
     * host.listSemanticModels().
     *
     * - If the user isn't signed in, listSemanticModels prompts for sign-in. If the user doesn't sign in,
     *   nothing opens: the document would immediately prompt again.
     * - If the list contains the model, it opens as listed, so its sheet shows the model's name.
     * - If the list fails for another reason or doesn't contain the model, the model opens with only its ID.
     *   Its document shows why the model can't be read, and reads the list again when the user retries.
     */
    async openSemanticModel(id: string) {

        let models: SemanticModelDetails[] = [];
        try {
            models = await host.listSemanticModels();
        } catch (error) {
            logger.logError(error);

            if (error instanceof AppError && error.code === ProblemCode.SignInRequired)
                return;
        }

        const model = findSemanticModel(models, id) ?? {
            id: id,
            name: "",
            endorsement: SemanticModelEndorsement.None,
            connectionMode: SemanticModelConnectionMode.Supported
        };

        app.openSemanticModel(model);
    }

    /**
     * The host could not read the settings file and started with the default settings. Notify the user, who
     * would otherwise find the options reset for no apparent reason. The file is overwritten the next time an
     * option changes.
     */
    settingsReadFailed() {
        logger.log("Settings: the file cannot be read", undefined, DiagnosticLevel.Basic, 0, "errorMessage", true);
        notificationCenter.add(new Notify(i18n(strings.errorUserSettingsReadError), null, null, true, true));
    }

    wait(seconds: number, signal: AbortSignal) {
        return new Promise<void>(resolve => {
            const timeout = window.setTimeout(resolve, seconds * 1000);
            signal.addEventListener("abort", () => {
                window.clearTimeout(timeout);
                resolve();
            }, { once: true });
        });
    }

    // sessionStorage survives a reload of the page, so a reloaded page continues from the stored number. A number
    // stored with another base URL belongs to another host process and is ignored: the page then reads every
    // event that the host holds.
    loadNext(): number {
        try {
            const cursor = <EventCursor>JSON.parse(sessionStorage.getItem(HostEvents.StorageKey));
            if (cursor && cursor.address == this.address && Number.isInteger(cursor.next) && cursor.next > 0)
                return cursor.next;
        } catch (ignore) {}

        return 0;
    }

    saveNext() {
        try {
            sessionStorage.setItem(HostEvents.StorageKey, JSON.stringify(<EventCursor>{ address: this.address, next: this.next }));
        } catch (ignore) {}
    }
}
