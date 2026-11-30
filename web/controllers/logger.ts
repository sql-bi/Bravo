/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dispatchable } from '../helpers/dispatchable';
import { Dic, Utils } from '../helpers/utils';
import { app, host, optionsController } from '../main';
import { AppError, AppErrorType } from '../model/exceptions';
import { i18n } from '../model/i18n';
import { pii } from '../model/pii';
import { strings } from '../model/strings';
import { DiagnosticLevel, LogBatch, LogRecord, LogRecordLevel } from '../generated/bravo';

export interface LogMessage {
    id: string
    name: string
    time: number
    objs?: any[]
    className?: string
}

export interface LogMessageUpdate {
    id: string
    obj: any
}
export interface LogMessageObj {
    content: any
    level?: DiagnosticLevel
}
export class Logger extends Dispatchable {

    static MaxMessages = 50;
    static HostPrefix = "[HOST]";

    static CheckSeconds = 5;
    checkTimeout = 0;
    hostCursor = 0;
    checking = false;
    logs: Dic<LogMessage> = {};
    _enabled = false;

    get enabled(): boolean {
        return this._enabled;
    }

    set enabled(enabled: boolean) {
        if (enabled == this._enabled) return;

        if (enabled) {
            this.checkTimeout = window.setInterval(() => {
                this.check();
            }, Logger.CheckSeconds * 1000);
        } else {
            window.clearInterval(this.checkTimeout);
        }
        this._enabled = enabled;
    }

    constructor(enabled: boolean) {
        super();

        this.enabled = enabled;

        if (enabled)
            this.check();

        optionsController.on("diagnosticLevel.change", () => {
            this.enabled = (optionsController.options.diagnosticLevel !== DiagnosticLevel.None);
        });

        // Show the uncaught errors and the unhandled promise rejections of the web UI in the diagnostics pane: in
        // the application window the user does not see the console of WebView2.
        window.addEventListener("error", event => this.logPageError(event.error ?? event.message));
        window.addEventListener("unhandledrejection", event => this.logPageError(event.reason));
    }

    check(): Promise<void> {
        if (!this.enabled || this.checking) return Promise.resolve();

        // The host holds its most recent log records, so the cursor alone determines which records are new. After a
        // reload of the page the cursor is 0 again, and the page reads every record that the host still holds.
        this.checking = true;
        return host.getLog(this.hostCursor)
            .then((batch: LogBatch) => {
                // Of the records that match the diagnostic level, the pane shows the newest MaxMessages. The matching
                // records beyond that number, and the records that the host no longer holds, whatever their level,
                // are only counted, and one message reports the count.
                const shown = batch.records.filter(record => Logger.LevelMatch(Logger.HostRecordLevel(record)));
                const records = shown.slice(-Logger.MaxMessages);
                const notKept = batch.next - this.hostCursor - batch.records.length;
                const notShown = notKept + shown.length - records.length;
                if (notShown > 0)
                    this.log(`${ Logger.HostPrefix } ${ notShown } earlier messages are not shown`, null, DiagnosticLevel.Basic);

                records.forEach(record => this.logHostRecord(record));
                this.hostCursor = batch.next;
            })
            .catch(ignore=>{})
            .finally(() => this.checking = false);
    }

    // The values of LogRecordLevel are strings, which cannot be compared by severity: list the levels that
    // indicate a problem.
    static HostProblemLevels: readonly LogRecordLevel[] = [LogRecordLevel.Warning, LogRecordLevel.Error, LogRecordLevel.Critical];

    // Warnings and errors are shown at the diagnostic level Basic and at Verbose, the other records only at
    // Verbose. The diagnostic level only filters what the pane shows: the host logs the same records at every
    // level.
    static HostRecordLevel(record: LogRecord): DiagnosticLevel {
        return (Logger.HostProblemLevels.includes(record.level) ? DiagnosticLevel.Basic : DiagnosticLevel.Verbose);
    }

    logHostRecord(record: LogRecord) {
        const level = Logger.HostRecordLevel(record);
        const isProblem = (level === DiagnosticLevel.Basic);
        // Remove the generic type arguments before taking the last segment of the category: they contain dots too.
        const category = record.category.replace(/<.*$/, "").split(".").pop();
        const name = `${ Logger.HostPrefix } ${ category }${ record.eventName ? `.${ record.eventName }` : "" }`;

        // For a record written while a request was handled, this trace ID is the second field of the traceId in
        // the problem details response of that request.
        const content: Dic<string> = { Message: record.message };
        if (record.traceId)
            content.TraceId = record.traceId;
        if (record.exception)
            content.Exception = record.exception;

        this.log(name, { content: content }, level, Date.parse(record.time), (isProblem || record.exception) ? "errorMessage" : "");
    }

    // A message that the web UI logs stays in the diagnostics pane and is never sent to the host, which has no
    // route to receive it. The failure that these messages most often describe is a host that does not respond.
    log(name: string, obj?: LogMessageObj, level: DiagnosticLevel = DiagnosticLevel.Basic, time?: number, className?: string, forceLogging = false): string {

        if (!forceLogging) {
            if (!this.enabled) return null;
            if (!Logger.LevelMatch(level)) return null;
        }

        let id = Utils.DOM.uniqueId();
        let message: LogMessage = {
            id: id,
            name: name,
            objs: [],
            time: time ? time : new Date().getTime(),
            className: className
        }

        if (obj)
            message.objs.push(this.sanitizeLogContent(obj));

        this.clearOldMessages();

        this.logs[message.id] = message;
        this.trigger("log", message);

        return id;
    }

    updateLog(id: string, obj: LogMessageObj) {
        if (!this.enabled) return;

        if (!obj) return;

        if (obj.level && !Logger.LevelMatch(obj.level)) return;

        if (id in this.logs) {
            let content = this.sanitizeLogContent(obj);
            this.logs[id].objs.push(content);
            this.trigger("logUpdate", <LogMessageUpdate>{ id: id, obj: content});
        }
    }

    logError(error: AppError) {
        console.error(error);

        const errorCode = (error.code ? `${error.type != AppErrorType.Managed ? "HTTP/" : "" }${ error.code }` : "");
        
        let errorDetails = error.details;
        try {
            errorDetails = JSON.parse(error.details);
        } catch(ignore){}

        const name = `${ i18n(strings.error) }${ errorCode ? ` ${ errorCode }` : "" }: ${ error.message }`;

        const content = {
            Code: errorCode,
            Message: error.message,
            TraceId: error.traceId,
            Details: errorDetails,
        }; 

        this.log(name, { content: content }, DiagnosticLevel.Basic, 0, "errorMessage", true);
    }

    logPageError(error: unknown) {
        const content = error instanceof Error
            ? { Message: error.message, Stack: error.stack }
            : { Message: String(error) };

        this.log(`${ i18n(strings.error) }: ${ content.Message }`, { content: content }, DiagnosticLevel.Basic, 0, "errorMessage", true);
    }

    sanitizeLogContent(content: LogMessageObj) {
        
        if (!content || !content.content) return null;

        let json = content.content;
        if (Utils.Obj.isString(json)) {
            try { 
                json = JSON.parse(json);
            } catch(ignore){
                return json;
            }
        } 
        return json;
    }

    clearOldMessages() {

        let ids = Object.keys(this.logs);
        let count = ids.length - Logger.MaxMessages;
        let deletedIds = [];
        for (let i = 0; i < count; i++) {
            deletedIds.push(ids[i]);
            delete this.logs[ids[i]];
        }
        if (deletedIds.length)
            this.trigger("logDelete", deletedIds);
    }

    clear() {
        this.logs = {};
    }

    exportMessage(message: LogMessage, destination: "clipboard"|"github", anonymize = true) {
        
        let objs = (anonymize ? Utils.Obj.anonymize(message.objs, pii) : message.objs);

        if (destination == "clipboard") {
            return JSON.stringify({
                name: message.name,
                objects: objs,
                time: message.time
            });
        } else if (destination == "github") {
            const maxLength = 500;
            let truncatedObjs = (objs ? JSON.stringify(objs) : "");
            if (truncatedObjs.length > maxLength) 
                truncatedObjs = truncatedObjs.substring(0, maxLength) + " [truncated]";
            return Logger.GithubIssueUrl(`${message.name}\n${truncatedObjs}`);
        }

        return null;
    }

    static LevelMatch(level: DiagnosticLevel) {
        
        if (level == optionsController.options.diagnosticLevel) {
            return true;
        } else if (level == DiagnosticLevel.Basic && optionsController.options.diagnosticLevel == DiagnosticLevel.Verbose) {
            return true;
        } else {
            return false;
        }
    }

    // The query parameters application-version, describe-problem and logs are ids of fields of the bug report
    // form, .github/ISSUE_TEMPLATE/bug_report.yml: a field that is renamed there must be renamed here too.
    static GithubIssueUrl(message: string, context: string = "") {
        const version = (app ? app.currentVersion.toString() : "");
        const problem = encodeURIComponent(message);

        return `https://github.com/sql-bi/bravo/issues/new?labels=bug%2Cuntriaged&template=bug_report.yml&application-version=${version}&describe-problem=${problem}&logs=${context}`;
    }
}