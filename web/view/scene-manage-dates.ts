/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { OptionsStore } from '../controllers/options';
import { Loader } from '../helpers/loader';
import { Dic, Utils, _ } from '../helpers/utils';
import { host, logger, optionsController, telemetry } from '../main';
import { DateConfiguration, DateOptions, TableNameStatus, isSameTableName } from '../model/dates';
import { Doc } from '../model/doc';
import { AppError } from '../model/exceptions';
import { tabulatorTextColumn } from '../model/extend-tabulator';
import { i18n } from '../model/i18n';
import { PBIDesktopReport } from '../model/pbi-report';
import { strings } from '../model/strings';
import { Menu, MenuItem } from './menu';
import { ErrorScene } from './scene-error';
import { DocScene } from './scene-doc';
import { ManageDatesSceneCalendar } from './scene-manage-dates-calendar';
import { ManageDatesSceneHolidays } from './scene-manage-dates-holidays';
import { ManageDatesSceneInterval } from './scene-manage-dates-interval';
import { ManageDatesSceneDates } from './scene-manage-dates-dates';
import { ManageDatesSceneTimeIntelligence } from './scene-manage-dates-time-intelligence';
import { ManageDatesPreviewScene } from './scene-manage-dates-preview';
import { PageType } from '../controllers/page';
import { ManageDatesScenePane } from './scene-manage-dates-pane';
import Split, { SplitObject } from "split.js";
import { Tabulator } from 'tabulator-tables';
import { DateConfigurationsResponse, DateTablesRequest } from '../controllers/host';
import { SampleRow } from '../model/model-changes';
import { TemplatesState } from './templates-notice';

export const TableNameOptions = ["dateTableName", "dateReferenceTableName", "holidaysTableName", "holidaysDefinitionTableName"] as const;
export type TableNameOption = typeof TableNameOptions[number];

// Raised when the user turns custom templates on or off, or changes the list.
const TEMPLATE_EVENTS = ["customTemplatesEnabled.change", "customDateTemplates.change"];

export interface ManageDatesConfig extends DateOptions {
    configurationIndex: number // The template that the user has chosen, in the list of the configurations
    region?: string
    customRegion?: string
    targetMeasuresMode?: string
}

export class ManageDatesScene extends DocScene {

    menu: Menu;
    modelCheckElement: HTMLElement;
    config: OptionsStore<ManageDatesConfig>;
    dateConfigurations: DateConfiguration[] = [];
    loadedConfiguration: string; // The first one as the report returned it, because the panes change its options
    previewButton: HTMLElement;
    panes: ManageDatesScenePane[] = [];
    calendarPane: ManageDatesSceneCalendar;
    scheduledUpdateTimeout: number;
    sampleDataTable: Tabulator;
    sampleDataSplit: SplitObject;
    toggleSampleDataButton: HTMLElement;
    configurationsRequest: AbortController | null = null; // The request that is running, or the last one
    modelCheck: AbortController | null = null; // The check that is running, or the last one
    templatesState: TemplatesState = { isComplete: true };
    
    constructor(id: string, container: HTMLElement, doc: Doc, type: PageType) {
        super(id, container, [doc.name, i18n(strings.ManageDates)], doc, type, true); 
        this.element.classList.add("manage-dates");

        this.config = new OptionsStore<ManageDatesConfig>();
    }

    get hasSampleData(): boolean {
        return (optionsController.options.customOptions.sizes.manageDates[0] < 100);
    }

    get report(): PBIDesktopReport {
        return <PBIDesktopReport>this.doc.sourceData;
    }

    get dateConfiguration(): DateConfiguration {
        return this.dateConfigurations[this.config.options.configurationIndex];
    }

    render() {
        if (!super.render()) return false;

        let html = `
            <div class="cols">
                <div class="col coll">
                    <div class="model-check">
                        <div class="notice">${i18n(strings.manageDatesModelCheck)}</div>
                        <div class="status">${Loader.html(true)}</div>
                    </div>
                </div>

                <div class="col colr">
                    <div class="date-config"></div>
                </div>
            </div>

            <div class="sample-data">
                <div class="panel-title">
                    <div class="notice">${i18n(strings.manageDatesSampleData)}</div>
                    <div class="toggle-table ctrl solo ${this.hasSampleData ? "icon-up expanded" : "icon-down"}"></div>
                </div>
                <div class="table">${Loader.html(true)}</div>
            </div>

            <div class="scene-action">
                <div class="do-proceed button disable-on-syncing" disabled>${i18n(strings.manageDatesPreviewCtrlTitle)}</div>
            </div>
        `;
        this.body.insertAdjacentHTML("beforeend", html);

        this.modelCheckElement = _(".model-check .status", this.body);
        this.previewButton = _(".do-proceed", this.body);
        this.toggleSampleDataButton = _(".sample-data .toggle-table", this.body);

        let menuContainer = _(".date-config", this.body);
        let loader = new Loader(menuContainer, true, true);

        this.sampleDataSplit = Split([`#${this.element.id} .cols`, `#${this.element.id} .sample-data`], {
            sizes: optionsController.options.customOptions.sizes.manageDates, 
            minSize: [400, 28],
            gutterSize: 20,
            direction: "vertical",
            cursor: "ns-resize",
            onDragEnd: sizes => {
                optionsController.update("customOptions.sizes.manageDates", sizes);

                const height = _(`#${this.element.id} .sample-data`).clientHeight;
                this.toggleSampleDataButtonStatus(height > 120);
            }
        });

        this.loadDateConfigurations()
            .then(() => {
                if (this.destroyed) return;

                loader.remove();

                const dateConfigurations = this.dateConfigurations;
                const calendarPane = new ManageDatesSceneCalendar(this.config, this.doc, dateConfigurations);
                calendarPane.templatesState = this.templatesState;
                this.calendarPane = calendarPane;
                this.panes.push(calendarPane);
                let intervalPane = new ManageDatesSceneInterval(this.config, this.doc, dateConfigurations);
                this.panes.push(intervalPane);
                let datesPane = new ManageDatesSceneDates(this.config, this.doc, dateConfigurations);
                this.panes.push(datesPane);
                let holidaysPane = new ManageDatesSceneHolidays(this.config, this.doc, dateConfigurations);
                this.panes.push(holidaysPane);
                let timeIntelligencePane = new ManageDatesSceneTimeIntelligence(this.config, this.doc, dateConfigurations);
                this.panes.push(timeIntelligencePane);

                this.menu = new Menu("date-config-menu", menuContainer, <Dic<MenuItem>>{
                    "calendar": {
                        name: i18n(strings.manageDatesMenuCalendar),
                        onRender: element => calendarPane.render(element),
                        onDestroy: () => calendarPane.destroy()
                    },
                    "interval": {
                        name: i18n(strings.manageDatesMenuInterval),
                        onRender: element => intervalPane.render(element),
                        // The list is created while its pane is hidden, and doesn't always notice when it comes into view.
                        onChange: () => intervalPane.itemBrowser.redraw(),
                        onDestroy: () => intervalPane.destroy()
                    },
                    "dates": {
                        name: i18n(strings.manageDatesMenuDates),
                        onRender: element => datesPane.render(element),
                        onDestroy: () => datesPane.destroy()
                    },
                    "holidays": {
                        name: i18n(strings.manageDatesMenuHolidays),
                        disabled: !this.dateConfiguration.holidaysAvailable,
                        onRender: element => holidaysPane.render(element),
                        onDestroy: () => holidaysPane.destroy()
                    },
                    "timeIntelligence": {
                        name: i18n(strings.manageDatesMenuTimeIntelligence),
                        disabled: !this.dateConfiguration.timeIntelligenceAvailable,
                        onRender: element => timeIntelligencePane.render(element),
                        onChange: () => timeIntelligencePane.itemBrowser.redraw(),
                        onDestroy: () => timeIntelligencePane.destroy()
                    },

                }, false);

                this.listen();
                this.loadSampleData();
            })
            .catch((error: AppError) => {
                if (this.destroyed || error.requestAborted) return;

                const errorScene = new ErrorScene(Utils.DOM.uniqueId(), this.element.parentElement, error, false, () => {
                    this.pop();
                    this.reload();
                });
                this.push(errorScene);
            });

        // Do not call this.update() because we already got date config - but we need to call any update functions in parents
        super.update();
    }

    async loadDateConfigurations() {
        const { signal } = this.createConfigurationsRequest();

        let response = await host.getReportDateConfigurations(this.report, false, signal);
        // If the only templates are on a slow network, there's nothing to show in the meantime.
        if (!response.configurations.length && !response.isComplete)
            response = await host.getReportDateConfigurations(this.report, true, signal);
        if (!response.configurations.length)
            throw (response.organizationProblem ?
                AppError.InitFromProblem(response.organizationProblem) :
                AppError.InitFromString(i18n(strings.errorManageDateNoTemplates)));
        if (this.destroyed) return;

        this.setDateConfigurations(response.configurations, response);
        // If the report already has options, they come first.
        this.loadedConfiguration = JSON.stringify(response.configurations[0]);
        this.config.options = {
            ...response.configurations[0].options,
            configurationIndex: 0
        };

        if (!response.isComplete)
            this.updateTemplates(true);
    }

    // Updates the list of the templates, and keeps what the user has chosen.
    async updateTemplates(waitForAll = false) {
        if (this.doc.orphan) return;

        const { signal } = this.createConfigurationsRequest();
        try {
            const response = await host.getReportDateConfigurations(this.report, waitForAll, signal);
            if (this.destroyed || !this.menu) return;

            const chosenConfiguration = this.dateConfiguration;
            const configurations = this.mergeDateConfigurations(response);
            if (!configurations.includes(chosenConfiguration)) {
                this.update();
                return;
            }

            this.setDateConfigurations(configurations, response);
            this.config.options.configurationIndex = configurations.indexOf(chosenConfiguration);
            this.calendarPane.update();

            // The template that was missing may be in the list now.
            if (!_(".status-incompatible", this.modelCheckElement).empty) {
                this.scheduleLoadSampleData();
                this.loadSampleData();
            }

            if (!response.isComplete && !waitForAll)
                this.updateTemplates(true);

        } catch (error) {
            // The page still works with the templates that it has.
            if (!error.requestAborted)
                try { logger.logError(error); } catch(ignore) {}
        }
    }

    // Combines the templates of a response with the ones that the page already has, which hold what the user has changed.
    mergeDateConfigurations(response: DateConfigurationsResponse): DateConfiguration[] {
        const configurations = response.configurations.map(configuration => {
            const knownConfiguration = this.dateConfigurations.find(({ templateId }) => templateId === configuration.templateId);
            // The user may have picked the template for this page before adding it to the list.
            return (knownConfiguration ? Object.assign(knownConfiguration, { templateType: configuration.templateType }) : configuration);
        });

        // The host doesn't list the templates that the user has picked only for this page. Until it has read all the
        // files, it can also leave out a template that still exists.
        const canUsePicked = optionsController.getOption("customTemplatesEnabled");
        const isPicked = ({ isCustom, isCurrent, templateType }: DateConfiguration) => (isCustom && !isCurrent && !templateType);
        const otherConfigurations = this.dateConfigurations
            .filter(configuration => !configurations.includes(configuration))
            .filter(configuration => isPicked(configuration) ? canUsePicked : !response.isComplete);

        return [...configurations, ...otherConfigurations];
    }

    setDateConfigurations(configurations: DateConfiguration[], templatesState: TemplatesState) {
        this.dateConfigurations = configurations;
        this.templatesState = templatesState;
        this.panes.forEach(pane => pane.dateConfigurations = configurations);
        if (this.calendarPane)
            this.calendarPane.templatesState = templatesState;
    }

    // Cancels the previous request, because a synchronization can come before its answer.
    createConfigurationsRequest(): AbortController {
        this.configurationsRequest?.abort();
        this.configurationsRequest = this.doc.createAbortController();

        return this.configurationsRequest;
    }

    // Shows some rows of the date table and whether the options can be applied. Only the last call counts.
    async loadSampleData() {
        this.cancelModelCheck();
        const modelCheck = this.doc.createAbortController();
        this.modelCheck = modelCheck;

        if (this.doc.orphan) {
            this.renderSampleDataError();
            this.renderModelCheck("incompatible", "error", i18n(strings.manageDatesStatusNotAvailable));
            return;
        }

        try {
            const status = await this.checkTableNames(modelCheck.signal);
            if (status != TableNameStatus.Available && status != TableNameStatus.Replaceable) {
                this.renderSampleDataError();
                this.renderModelCheck("incompatible", "alert", i18n(strings.manageDatesStatusIncompatible));
                return;
            }

            const rows = await host.getDatesSample(this.report, this.createRequest(), modelCheck.signal);
            this.updateSampleData(rows);
            if (!this.canEdit)
                this.renderModelCheck("incompatible", "error", i18n(strings.manageDatesStatusNotAvailable));
            else if (status == TableNameStatus.Replaceable)
                this.renderModelCheck("compatible", "updatable", i18n(strings.manageDatesStatusCompatible));
            else
                this.renderModelCheck("ok", "valid", i18n(strings.manageDatesStatusOk));

        } catch (error) {
            if (modelCheck.signal.aborted) return;

            this.showModelCheckError(error);
        }
    }

    showModelCheckError(error: AppError) {
        this.renderSampleDataError();

        // i18n removes whatever looks like a tag, so add the error as text.
        this.renderModelCheck("incompatible", "error", i18n(strings.manageDatesStatusError));
        _(".message", this.modelCheckElement).append(error.toString(false, false, false));

        try { logger.logError(error); } catch(ignore) {}
    }

    renderSampleDataError() {
        this.clearSampleData();
        _(".sample-data .table", this.element).innerHTML = `<div class="error">${i18n(strings.manageDatesSampleDataError)}</div>`;
    }

    updateSampleData(data: SampleRow[]) {
        this.clearSampleData();
        this.sampleDataTable = new Tabulator(`#${this.element.id} .sample-data .table`, {
            maxHeight: "100%",
            renderVerticalBuffer: 1000, 
            //layout: "fitColumns",
            placeholder: " ", // This fixes scrollbar appearing with empty tables
            columnDefaults:{
                maxWidth: 100,
                ...tabulatorTextColumn
            },
            autoColumns: true,
            data: data
        });
    }

    toggleSampleDataButtonStatus(toggle: boolean) {
        this.toggleSampleDataButton.toggleClass("expanded", toggle);
        this.toggleSampleDataButton.classList.remove(`icon-${toggle ? "down" : "up"}`);
        this.toggleSampleDataButton.classList.add(`icon-${toggle ? "up" : "down"}`);
    }

    toggleSampleData(toggle: boolean) {
        this.toggleSampleDataButtonStatus(toggle);

        const sizes = (toggle ? [75, 25] : [100, 0]);
        optionsController.update("customOptions.sizes.manageDates", sizes);
        this.sampleDataSplit.setSizes(sizes);
    }

    // Leaves out what only the page needs, because the host refuses the options that it doesn't know.
    createRequest(): DateTablesRequest {
        const { configurationIndex, region, customRegion, targetMeasuresMode, ...options } = this.config.options;

        return Utils.Obj.clone({ templateId: this.dateConfiguration.templateId, options });
    }

    clearSampleData() {
        if (this.sampleDataTable) {
            this.sampleDataTable.destroy();
            this.sampleDataTable = null;
        }
    }

    listen() {
        this.config.on("change", (changedOptions: any)=>{
            this.scheduleUpdate();
        });

        this.config.on("availability.change", (changedOptions: any)=>{
            this.updateAvailableFeatures();
        });

        optionsController.on(TEMPLATE_EVENTS, () => this.updateTemplates(), this.id);

        this.previewButton.addEventListener("click", e => {
            e.preventDefault();

            if (!this.canEdit || this.previewButton.hasAttribute("disabled")) return;

            telemetry.track("Manage Dates: Preview");

            const previewScene: ManageDatesPreviewScene = new ManageDatesPreviewScene(Utils.DOM.uniqueId(), this.element.parentElement, this.path, this.doc, this.type, this.dateConfiguration, this.createRequest(), () => this.syncIfReportHasChanged(previewScene));
            this.push(previewScene);
        }); 

        this.toggleSampleDataButton.addEventListener("click", e => {
            e.preventDefault();
            let toggle = !this.toggleSampleDataButton.classList.contains("expanded");
            this.toggleSampleData(toggle);
        });
    }

    scheduleUpdate() {
        // What a running check finds is already out of date.
        this.modelCheck?.abort();

        if (this.scheduledUpdateTimeout) return;

        this.scheduleLoadSampleData();

        this.scheduledUpdateTimeout = window.setTimeout(() => this.loadSampleData(), 1500);
    }

    // Drops the check that is scheduled or running, because what it finds is already out of date.
    cancelModelCheck() {
        window.clearTimeout(this.scheduledUpdateTimeout);
        this.scheduledUpdateTimeout = null;
        this.modelCheck?.abort();
    }

    update() {
        if (!super.update()) return false;

        this.cancelModelCheck();
        // The first configurations haven't arrived yet, and render does the rest when they do.
        if (!this.menu) return true;

        this.scheduleLoadSampleData();
        this.reloadDateConfigurations();

        return true;
    }

    async reloadDateConfigurations() {
        try {
            if (!this.doc.orphan) {
                await this.loadDateConfigurations();
                if (this.destroyed) return;

                this.updateAvailableFeatures();
                this.panes.forEach(pane => pane.update());
            }
            this.loadSampleData();

        } catch (error) {
            if (!this.destroyed && !error.requestAborted)
                this.showModelCheckError(error);
        }
    }

    // Power BI Desktop can accept the changes just before the user cancels them. The preview is then out of date.
    async syncIfReportHasChanged(previewScene: ManageDatesPreviewScene) {
        try {
            const { configurations } = await host.getReportDateConfigurations(this.report, false, this.doc.createAbortController().signal);
            if (this.destroyed || JSON.stringify(configurations[0]) == this.loadedConfiguration) return;

            this.doc.updateCount++;
            this.trigger("sync");
            previewScene.close();

        } catch (error) {
            // There's nothing to tell the user, who only wanted to go back. The next request shows its own error.
        }
    }

    updateAvailableFeatures() {
        this.menu.disable("holidays", !this.dateConfiguration.holidaysAvailable);
        this.menu.disable("timeIntelligence", !this.dateConfiguration.timeIntelligenceAvailable);
    }

    // Returns the worst status among the tables that the options would create.
    async checkTableNames(signal: AbortSignal): Promise<TableNameStatus> {

        const { options } = this.config;
        const hasHolidays = (this.dateConfiguration.holidaysAvailable && options.holidaysEnabled);
        const newNames = TableNameOptions
            .filter(option => hasHolidays || !option.startsWith("holidays"))
            .map(option => options[option]);

        // On a new report, compare the names of the holidays tables even if holidays are off, because the library then
        // deletes the tables that have the names in the template. The tables of an existing calendar keep their names.
        const hasCalendar = this.dateConfigurations[0].isCurrent;
        const names = (hasCalendar ? newNames : TableNameOptions.map(option => options[option])).filter(name => name !== undefined);
        if (names.some((name, index) => names.slice(index + 1).some(otherName => isSameTableName(name, otherName))))
            return TableNameStatus.Invalid;

        const statuses = await host.checkDateTableNames(this.report, newNames, signal);

        const priorities = [TableNameStatus.Invalid, TableNameStatus.Taken, TableNameStatus.Replaceable, TableNameStatus.Available];
        return priorities.find(status => statuses.includes(status));
    }

    scheduleLoadSampleData() {
        this.clearSampleData();
        new Loader(_(".sample-data .table", this.element), false, true);
        new Loader(this.modelCheckElement, false, true);
    }

    renderModelCheck(status: "ok" | "compatible" | "incompatible", icon: string, message: string) {
        this.modelCheckElement.innerHTML = `
            <div class="status-${status}">
                <div class="icon icon-${icon}"></div>
                <div class="message">${message}</div>  
            </div>
        `;
        this.toggleDisabled(this.previewButton, status == "incompatible" || !this.canEdit);
    }

    destroy() {
        TEMPLATE_EVENTS.forEach(event => optionsController.off(event, this.id));
        this.configurationsRequest?.abort();
        this.cancelModelCheck();
        this.clearSampleData();
        if (this.sampleDataSplit) {
            this.sampleDataSplit.destroy();
            this.sampleDataSplit = null;
        }
        this.menu?.destroy();
        this.menu = null;
        this.config = null;
        this.panes = null;

        super.destroy();
    }
}