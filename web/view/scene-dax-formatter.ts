/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/
import { app, host, optionsController, telemetry, themeController } from '../main';
import { i18n } from '../model/i18n'; 
import { Tabulator  } from 'tabulator-tables';
import { Dic, Utils, _, __ } from '../helpers/utils';
import { Doc, DocType, MeasureStatus } from '../model/doc';
import { strings } from '../model/strings';
import { Alert } from './alert';
import { DaxLineBreakStyle, FormattedMeasure, PreviewOptions, TabularMeasure, daxName } from '../model/tabular';
import { ContextMenu } from '../helpers/contextmenu';
import { Loader } from '../helpers/loader';
import { DocScene } from './scene-doc';
import { LoaderScene } from './scene-loader';
import { ErrorScene } from './scene-error';
import { FormatOptions, LineBreakStyle } from '../controllers/host';
import { SuccessScene } from './scene-success';
import { AppError, AppProblem } from '../model/exceptions';
import { ClientOptionsFormattingRegion, DaxFormatterLineStyle, DaxFormatterSpacingStyle } from '../controllers/options';
import { PageType } from '../controllers/page';
import { tabulatorTextTooltip } from '../model/extend-tabulator';
import { MultiViewPane, MultiViewPaneMode, ViewPane } from './multiview-pane';
import { DaxEditor } from './dax-editor';
import { Confirm } from './confirm';
import { CopyError } from './copy-error';
import { DialogResponse } from './dialog';

export class DaxFormatterScene extends DocScene {

    // www.daxformatter.com refuses an address of about 8,130 characters.
    static MAX_ADDRESS_LENGTH = 8000;

    // The options that need new previews. The style of the line breaks changes only what Bravo writes to a model.
    static PREVIEW_OPTION_EVENTS = [
        "customOptions.formatting.preview.change",
        "customOptions.formatting.region.change",
        "customOptions.formatting.daxFormatter.lineStyle.change",
        "customOptions.formatting.daxFormatter.spacingStyle.change"
    ];

    table: Tabulator;
    
    previewContainer: HTMLElement;
    previewOverlay: HTMLElement;
    previewPane: MultiViewPane;
    formattedEditor: DaxEditor;
    currentEditor: DaxEditor;

    searchBox: HTMLInputElement;
    formatButton: HTMLElement;
    activeMeasure: TabularMeasure;
    previewing: Dic<boolean> = {};
    // Why the last request for previews failed, until the next one.
    previewFailure: { error: AppError, measures: TabularMeasure[] } | null = null;

    showMeasuresWithErrorsOnly = false;

    get formattableMeasures(): TabularMeasure[] {
        if (!optionsController.options.customOptions.formatting.daxFormatter.includeTimeIntelligence) {
            return this.doc.measures.filter(measure => !measure.isCreatedByManageDates);
        }
        return this.doc.measures;
    }

    get lineBreakStyle(): LineBreakStyle {
        const styles: { [key: number]: LineBreakStyle } = {
            [DaxLineBreakStyle.None]: "sameLine",
            [DaxLineBreakStyle.InitialLineBreak]: "newLine",
            [DaxLineBreakStyle.Auto]: "auto"
        };

        return styles[optionsController.options.customOptions.formatting.daxFormatter.lineBreakStyle];
    }

    get previewOptions(): PreviewOptions {
        const formattingOptions = optionsController.options.customOptions.formatting;

        return {
            region: formattingOptions.region,
            lineStyle: formattingOptions.daxFormatter.lineStyle,
            spacingStyle: formattingOptions.daxFormatter.spacingStyle
        };
    }

    // Closing a tab removes its pages from the document, but doesn't destroy them.
    get isTabClosed(): boolean {
        return !this.element.isConnected;
    }

    get canFormat(): boolean {
        return this.canEdit;
    }

    constructor(id: string, container: HTMLElement, doc: Doc, type: PageType) {
        super(id, container, [doc.name, i18n(strings.DaxFormatter)], doc, type, true);

        this.element.classList.add("dax-formatter");
    }

    updateEditor(editor: DaxEditor, measure?: TabularMeasure | FormattedMeasure) {
        
        editor.removeErrors();

        if (measure && measure.expression) {
            editor.value = measure.expression;
            const errors = (<FormattedMeasure>measure).errors;
            if (errors)
                editor.highlightErrors(errors);
        } else {
            editor.value = "";
        }
    }

    render() {
        if (!super.render()) return false;

        let html = `
            <div class="summary">
                <p></p>
            </div>

            <div class="cols">
                <div class="col coll browser">
                    <div class="toolbar">
                        <div class="search">
                            <input type="search" placeholder="${i18n(strings.searchMeasurePlaceholder)}" class="disable-if-empty">
                        </div>

                        <div class="filter-measures-with-errors toggle icon-filter-errors disable-if-empty" title="${i18n(strings.filterMeasuresWithErrorsCtrlTitle)}" disabled></div>
                    </div>
                    <div class="table"></div>
                </div>
                <div class="col colr">
                    <div class="preview" hidden></div>
                </div>
            </div>

            <div class="scene-action">
                <div class="privacy-explanation">
                    <div class="icon icon-privacy"></div>
                    <p>${this.doc.type == DocType.dataset ? `<span class="read-only-reason hide-if-editable">${i18n(strings.sceneUnsupportedReasonReadOnly)}</span>` : ""}
                    ${i18n(strings.daxFormatterAgreement)} 
                    <span class="show-data-usage link">${i18n(strings.dataUsageLink)}</span>
                    </p>
                </div>
                <div class="do-format button disable-on-syncing enable-if-editable" disabled>${i18n(!this.canFormat && this.doc.type == DocType.vpax ? strings.daxFormatterFormatDisabled : strings.daxFormatterFormat)}</div>
            </div>
        `;
        this.body.insertAdjacentHTML("beforeend", html);

        this.previewContainer = _(".preview", this.body);

        this.previewPane = new MultiViewPane(Utils.DOM.uniqueId(), _(".preview", this.body), <Dic<ViewPane>>{
            "current": {
                name: i18n(strings.daxFormatterOriginalCode),
                onRender: element => {
                    this.currentEditor = new DaxEditor(Utils.DOM.uniqueId(), element, optionsController.options.customOptions.editor.zoom, optionsController.options.customOptions.editor.wrapping, optionsController.options.customOptions.editor.whitespaces);
                },
                onChange: element => {
                    if (this.currentEditor)
                        this.updateEditor(this.currentEditor, this.activeMeasure);
                }
            },
            "formatted": {
                name: i18n(strings.daxFormatterFormattedCode),
                onRender: element => {
                    this.formattedEditor = new DaxEditor(Utils.DOM.uniqueId(), element, optionsController.options.customOptions.editor.zoom, optionsController.options.customOptions.editor.wrapping, optionsController.options.customOptions.editor.whitespaces, [
                        {
                            className: ["refresh", "disable-on-syncing"],
                            icon: "refresh",
                            title: i18n(strings.refreshPreviewCtrlTitle),
                            onClick: (e) => {
                                this.generateFormattedPreview(this.formattableMeasures);
                            }
                        },
                        {
                            className: ["open-with-dax-formatter", "disable-on-syncing"],
                            icon: "send-to-dax-formatter",
                            title: i18n(strings.openWithDaxFormatterCtrlTitle),
                            onClick: (e) => {
                                this.formatWithDaxFormatter();
                            }
                        }
                    ]);
                },
                onChange: () => this.renderPreview()
            }
        }, optionsController.options.customOptions.formatting.previewLayout, optionsController.options.customOptions.sizes.formatDax);


        this.previewOverlay = document.createElement("div");
        this.previewOverlay.classList.add("preview-overlay");
        _("#body-formatted", this.body).append(this.previewOverlay);

        this.searchBox = <HTMLInputElement>_(".search input", this.body);
        this.formatButton = _(".do-format", this.body);

        this.update();

        this.listen();
    }

    show() {
        super.show();

        // The measures may have changed while the user was on another page.
        if (this.table)
            this.maybeAutoGenerateFormattedPreview();
    }

    // Shows what there is about the open measure: its preview, or why there isn't one.
    renderPreview() {
        if (!this.activeMeasure) return;

        const key = daxName(this.activeMeasure.tableName, this.activeMeasure.name);
        if (key in this.doc.formattedMeasures) {
            this.togglePreviewOverlay(false);
            this.updateEditor(this.formattedEditor, this.doc.formattedMeasures[key]);
            return;
        }

        this.updateEditor(this.formattedEditor);
        if (key in this.previewing)
            this.renderPreviewLoading();
        else if (this.previewFailure?.measures.includes(this.activeMeasure))
            this.renderPreviewError();
        else
            this.renderPreviewOverlay();
    }

    renderPreviewOverlay() {
        // Another tab may show the same switch, and a label would turn on the first one in the document.
        const switchId = Utils.DOM.uniqueId();

        let html = `
            <div class="gen-preview-action">
                ${i18n(strings.daxFormatterPreviewDesc)} 
                <span class="show-data-usage link hide-if-editable">${i18n(strings.dataUsageLink)}</span>

                <div class="gen-preview-ctrl">
                    <span class="gen-preview button button-alt">${i18n(strings.daxFormatterPreviewButton)}</span>
                    <span class="gen-preview-all button button-alt">${i18n(strings.daxFormatterPreviewAllButton)}</span>
                </div>
                
                <label class="switch"><input type="checkbox" id="${switchId}" class="automatic-preview" ${optionsController.options.customOptions.formatting.preview ? "checked" : ""}><span class="slider"></span></label> <label for="${switchId}">${i18n(strings.daxFormatterAutoPreviewOption)}</label>
            </div>
        `;
        this.previewOverlay.innerHTML = html;
        this.togglePreviewOverlay(true);
    }

    renderPreviewError() {

        const { error, measures } = this.previewFailure;

        this.previewOverlay.innerHTML = `
            <div class="notice">
                <div>
                    <p>${error.message}</p>
                    <p class="details-text"></p>
                    <p>${CopyError.html()}</p>
                    <div class="retry-preview button button-alt">${i18n(strings.errorRetry)}</div>
                </div>
            </div>
        `;
        this.togglePreviewOverlay(true);

        // The details are the technical message of the error's cause, so they're shown as text, never as markup.
        _(".details-text", this.previewOverlay).textContent = error.details ?? "";

        CopyError.listen(this.previewOverlay, error.toString(true, true, true, true));

        _(".retry-preview", this.previewOverlay).addEventListener("click", e => {
            e.preventDefault();
            this.generateFormattedPreview(measures);
        });
    }

    togglePreviewOverlay(toggle: boolean) {
        if (this.previewOverlay) {
            this.previewOverlay.toggle(toggle)
        }
    }

    renderPreviewLoading() {
        new Loader(this.previewOverlay, false);
        this.togglePreviewOverlay(true);
    }

    // Sends the measures without a click only while the user is on this page, and only if a preview is missing or out of
    // date.
    maybeAutoGenerateFormattedPreview() {
        // "Close others" shows some tabs for an instant before it closes them, so wait until it has finished.
        window.setTimeout(() => {
            if (this.needsAutomaticPreview())
                this.generateFormattedPreview(this.formattableMeasures);
        }, 0);
    }

    needsAutomaticPreview(): boolean {
        if (!optionsController.options.customOptions.formatting.preview) return false;

        const isVisible = (this.element.getClientRects().length > 0);
        if (!isVisible || !Utils.Obj.isEmpty(this.previewing)) return false;

        const measures = this.formattableMeasures;
        if (!measures.length) return false;

        const options = this.previewOptions;
        return measures.some(measure => !this.doc.getPreview(measure, options));
    }

    async generateFormattedPreview(measures: TabularMeasure[]) {

        if (!measures.length || !measures[0]) return;

        const docMeasures = this.doc.measures;
        const keys = measures.map(measure => daxName(measure.tableName, measure.name));
        keys.forEach(key => {
            this.previewing[key] = true;
        });
        this.previewFailure = null;

        if (this.activeMeasure)
            this.renderPreviewLoading();
        else
            this.togglePreview(false);
        this.updateMeasuresStatus();

        let failure: AppError = null;
        try {
            await this.requestPreviews(measures, this.getFormatOptions(measures));
        } catch (error) {
            failure = error;
        }

        if (this.isTabClosed) return;

        keys.forEach(key => {
            delete this.previewing[key];
        });

        // If a synchronization has replaced the measures in the meantime, a failure is about the old ones.
        if (this.doc.measures === docMeasures) {
            // An option may have removed some of the measures from the list, and "Retry" must not send them.
            const listedMeasures = new Set(this.formattableMeasures);
            const measuresToRetry = measures.filter(measure => listedMeasures.has(measure));
            const canRetry = (failure !== null && measuresToRetry.length > 0);
            this.previewFailure = (canRetry ? { error: failure, measures: measuresToRetry } : null);
        }
        this.updateMeasuresStatus();
        this.updateSummary();

        if (this.previewFailure) {
            this.showPreviewFailure();
        } else {
            this.renderPreview();
            // An option or a measure may have changed in the meantime.
            this.maybeAutoGenerateFormattedPreview();
        }
    }

    // Asks the service for the previews, and keeps them unless a synchronization has replaced the measures in the
    // meantime.
    async requestPreviews(measures: TabularMeasure[], formatOptions: FormatOptions, signal?: AbortSignal): Promise<FormattedMeasure[]> {
        const options = this.previewOptions;
        const docMeasures = this.doc.measures;
        const results = await host.formatDax(measures, formatOptions, this.doc.source, signal);
        const previews = results.map((result, index) => ({ ...measures[index], ...result, options: options }));

        if (this.doc.measures === docMeasures)
            this.doc.addPreviews(previews, this.previewOptions);

        return previews;
    }

    showPreviewFailure() {
        this.togglePreview(true);
        this.previewPane.showPane("formatted");
        this.renderPreviewError();
    }

    togglePreview(toggle: boolean) {
        this.previewContainer.toggle(toggle);
        if (toggle)
            this.previewPane.updateLayout();
    }

    deselectMeasures() {
        if (this.table) {
            this.table.deselectRow();
            __(".row-active", this.table.element).forEach((el: HTMLElement) => {
                el.classList.remove("row-active");
            });
        }

        this.activeMeasure = null;
        if (this.previewFailure)
            this.showPreviewFailure();
        else
            this.togglePreview(false);

        this.toggleDisabled(this.formatButton, true);
    }

    updateMeasuresStatus() {
        
        let canFilter = false;

        if (this.table) {

            // If the table is not initialized yet it could raise an error
            try {
                this.table.redraw(true);
            } catch(ignore) {};

            if (!Utils.Obj.isEmpty(this.doc.formattedMeasures))
                canFilter = true;
        }

        _(".filter-measures-with-errors", this.element).toggleAttr("disabled", !canFilter);
        _(".filter-unformatted-measures", this.element).toggleAttr("disabled", !canFilter);
    }

    updateTable() {

        this.deselectMeasures();
        let data = this.formattableMeasures;

        if (!this.table) {

            let columns: Tabulator.ColumnDefinition[] = [];
            if (this.canFormat) {
                columns.push({
                    formatter:"rowSelection", 
                    titleFormatter:"rowSelection", 
                    titleFormatterParams:{
                        rowRange:"active"
                    },
                    hozAlign: "center", 
                    headerHozAlign: "center",
                    cssClass: "column-select",
                    headerSort: false, 
                    resizable: false, 
                    width: 40,
                    cellClick: (e, cell) => {
                        cell.getRow().toggleSelect();
                    }
                });
            }
            columns.push({ 
                //field: "Icon", 
                title: "", 
                hozAlign:"center", 
                resizable: false, 
                width: 40,
                cssClass: "column-icon",
                formatter: (cell) => {

                    const measure = <TabularMeasure>cell.getData();

                    if (daxName(measure.tableName, measure.name) in this.previewing) 
                        return `<div class="loader"></div>`;

                    const status = this.doc.analizeMeasure(measure);

                    if (status == MeasureStatus.NotFormatted) {
                        return `<div class="icon icon-unformatted" title="${i18n(strings.columnMeasureNotFormattedTooltip)}"></div>`;
                    } else if (status == MeasureStatus.WithErrors) {
                        return `<div class="icon icon-alert" title="${i18n(strings.columnMeasureWithError)}"></div>`;
                    } else if (status == MeasureStatus.Formatted) {
                        return `<div class="icon icon-completed" title="${i18n(strings.columnMeasureFormatted)}"></div>`;
                    } else {
                        return "";
                    }
                }, 
                sorter: (a, b, aRow, bRow, column, dir, sorterParams) => {
                    const measureA = <TabularMeasure>aRow.getData();
                    const measureAStatus = this.doc.analizeMeasure(measureA);
                    const measureB = <TabularMeasure>bRow.getData();
                    const measureBStatus = this.doc.analizeMeasure(measureB);
             
                    a = `${measureAStatus}_${measureA.name}`;
                    b = `${measureBStatus}_${measureB.name}`;
                    
                    return String(a).toLowerCase().localeCompare(String(b).toLowerCase());
                }
            });

   
            columns.push({ 
                field: "name", 
                title: i18n(strings.tableColMeasure),
                tooltip: tabulatorTextTooltip,
                cssClass: "column-name",
                bottomCalc: this.canFormat ? "count" : null,
                bottomCalcFormatter: (cell)=> i18n(strings.tableSelectedCount, {count: this.table.getSelectedData().length}),
                resizable: false
            });

            /*columns.push({ 
                field: "tableName", 
                width: 100,
                title: i18n(strings.tableColTable)
            });*/

            const tableConfig: Tabulator.Options = {
                maxHeight: "100%",
                layout: "fitColumns",
                placeholder: " ", // This fixes scrollbar appearing with empty tables
                initialFilter: data => this.measuresFilter(data),
                initialSort:[
                    {column: "name", dir: "asc"}, 
                ],
                rowFormatter: row => {
                    try { //Bypass calc rows
                        if ((<any>row)._row && (<any>row)._row.type == "calc") return;

                        const measure = <TabularMeasure>row.getData();
                        if (daxName(measure.tableName, measure.name) in this.previewing) 
                            return;

                        let element = row.getElement();
                        element.classList.remove("row-error", "row-highlighted");
                        if (measure.isHidden)
                            element.classList.add("row-hidden");

                        const status = this.doc.analizeMeasure(measure);
                        if (status == MeasureStatus.WithErrors) {
                            element.classList.add("row-error");
                        } else if (status == MeasureStatus.NotFormatted) {
                            element.classList.add("row-highlighted");
                        }
                    }catch(ignore){}
                },
                columns: columns,
                data: data
            };

            this.table = new Tabulator(`#${this.element.id} .table`, tableConfig);
            this.table.on("rowSelectionChanged", (data: any[], rows: Tabulator.RowComponent[]) =>{
                this.table.recalc();
                this.toggleDisabled(this.formatButton, !rows.length || !this.canFormat);
            });
            this.table.on("rowClick", (e, row) => {

                this.activeMeasure = row.getData();

                __(".row-active", this.table.element).forEach((el: HTMLElement) => {
                    el.classList.remove("row-active");
                });

                row.getElement().classList.add("row-active");

                this.togglePreview(true);
                
            });

        } else {
            this.table.setData(data);
        }
    }


    update() {
        if (!super.update()) return false;

        this.previewFailure = null;
        this.updateTable();
        this.maybeAutoGenerateFormattedPreview();

        this.updateSummary();
    }

    updateSummary() {

        let summary = {
            count: this.formattableMeasures.length,
            analyzable: 0,
            errors: 0,
            formattable: 0
        };
        this.formattableMeasures.forEach(measure => {
            const status = this.doc.analizeMeasure(measure);
            if (status == MeasureStatus.NotAnalyzed) {
                summary.analyzable += 1;
            } else if (status == MeasureStatus.NotFormatted) {
                summary.formattable += 1;
            } else if (status == MeasureStatus.WithErrors) {
                summary.errors += 1;
            }
        });

        _(".summary p", this.element).innerHTML = i18n(summary.analyzable ? strings.daxFormatterSummary : strings.daxFormatterSummaryNoAnalysis, summary);
    }

    getFormatOptions(measures: TabularMeasure[]): FormatOptions {

        // Set separators according to the region
        const separators: {[key: string]: string[]}  = {
            [ClientOptionsFormattingRegion.US]: [',', '.'],
            [ClientOptionsFormattingRegion.EU]: [';', ',']
        };
        let region = <string>optionsController.options.customOptions.formatting.region;
    
        if (!(region in separators)) {
  
            let lastC = -1;
            let lastR;
            for (let r in separators) {
                let c = (measures[0].expression.match(new RegExp(separators[r][0], 'gmi')) || []).length;
                if (c > lastC) {
                    lastR = r;
                    lastC = c;
                }
            }
            region = lastR;
        }

        const daxFormatterOptions = optionsController.options.customOptions.formatting.daxFormatter;

        return {
            useShortLines: (daxFormatterOptions.lineStyle == DaxFormatterLineStyle.ShortLine),
            skipSpaceAfterFunctions: (daxFormatterOptions.spacingStyle == DaxFormatterSpacingStyle.NoSpaceAfterFunction),
            listSeparator: separators[region][0],
            decimalSeparator: separators[region][1]
        };
    }

    // Formats the selected measures and writes them to the model: all of them, or none if anything goes wrong.
    async format() {
        if (!this.canFormat) return;

        // The selection, the expressions and the options can change during the requests. What counts is what they were
        // at the click.
        const measures: TabularMeasure[] = this.table.getSelectedData();
        if (!measures.length) return;
        const lineBreakStyle = this.lineBreakStyle;

        if (this.doc.type == DocType.dataset && !await this.confirmDatasetUpdate()) return;

        telemetry.track("Format", { "Count": measures.length });

        const abortController = this.doc.createAbortController();
        const updateId = Utils.Text.uuid();
        let isUpdating = false;
        const loader = new LoaderScene(Utils.DOM.uniqueId(), this.element.parentElement, i18n(strings.formattingMeasures), () => {
            if (!isUpdating) {
                abortController.abort();
                return true;
            }

            // The engine may have already accepted the changes, so wait for the host to say how the update ends.
            loader.update(i18n(strings.daxFormatterCanceling));
            host.cancelMeasureUpdate(updateId).catch(() => {});
            return false;
        });
        this.push(loader);

        try {
            const formattedMeasures = await this.getFormattedMeasures(measures, abortController.signal);
            const updates = formattedMeasures.map((formattedMeasure, index) => ({
                tableName: formattedMeasure.tableName,
                name: formattedMeasure.name,
                expression: measures[index].expression,
                formattedExpression: formattedMeasure.expression
            }));
            isUpdating = true;
            const brokenMeasures = await host.updateMeasures(this.doc, updateId, updates, lineBreakStyle, abortController.signal);
            if (!brokenMeasures) {
                loader.pop();
                return;
            }

            this.doc.updateMeasures(formattedMeasures);
            this.updateTable();

            const warnings = brokenMeasures.map(measure => `${daxName(measure.tableName, measure.name)}: ${measure.error}`);
            const message = i18n(warnings.length ? strings.daxFormatterMeasuresBroken : strings.daxFormatterSuccessSceneMessage, { count: measures.length });
            this.splice(new SuccessScene(Utils.DOM.uniqueId(), this.element.parentElement, message, warnings));

        } catch (error) {
            if (error.requestAborted) return;

            this.splice(new ErrorScene(Utils.DOM.uniqueId(), this.element.parentElement, error, true));

        } finally {
            this.updateMeasuresStatus();
            this.updateSummary();
        }
    }

    // Asks before changing a dataset, because other people use it and nobody can undo the change.
    async confirmDatasetUpdate(): Promise<boolean> {
        const dialog = new Confirm("format-dataset");
        const response = <Promise<DialogResponse>>dialog.show(i18n(strings.daxFormatterDatasetConfirm));
        // The names can come from other people, so show them as text, never as markup.
        _(".dataset-name", dialog.element).textContent = this.doc.name;
        _(".workspace-name", dialog.element).textContent = this.doc.workspaceName;

        return (await response).action == "ok";
    }

    // Returns the previews of the measures, and sends the service only the ones whose preview is missing or out of date,
    // or has errors.
    async getFormattedMeasures(measures: TabularMeasure[], signal: AbortSignal): Promise<FormattedMeasure[]> {
        const options = this.previewOptions;
        const previews = new Map(measures.map(measure => [measure, this.doc.getPreview(measure, options)]));
        // The errors can come from the separators that "Auto" picked for an earlier request, so a different selection can
        // make them go away.
        const measuresToSend = measures.filter(measure => {
            const preview = previews.get(measure);
            return !preview || preview.errors.length > 0;
        });

        if (measuresToSend.length) {
            // "Auto" picks the separators from the first selected measure, even if that one isn't sent.
            const newPreviews = await this.requestPreviews(measuresToSend, this.getFormatOptions(measures), signal);
            measuresToSend.forEach((measure, index) => {
                previews.set(measure, newPreviews[index]);
            });

            this.previewFailure = null;
            this.togglePreview(!!this.activeMeasure);
            this.renderPreview();
        }

        const formattedMeasures = [...previews.values()];
        const measuresWithErrors = formattedMeasures.filter(measure => measure.errors?.length);
        if (measuresWithErrors.length) {
            const names = measuresWithErrors.map(measure => daxName(measure.tableName, measure.name));
            throw AppError.InitFromProblemCode(AppProblem.TOMDatabaseUpdateErrorMeasure, undefined, names.join(", "));
        }

        return formattedMeasures;
    }

    listen() {
        this.searchBox.addEventListener("input", () => this.applyFilters());
        this.searchBox.addEventListener('contextmenu', e => {
            e.preventDefault();

            let el = <HTMLInputElement>e.currentTarget;
            if (el.hasAttribute("disabled")) return;

            let selection = el.value.substring(el.selectionStart, el.selectionEnd);
            ContextMenu.editorContextMenu(e, selection, el.value, el);
        });


        _(".filter-measures-with-errors", this.body).addEventListener("click", e => {
            e.preventDefault();
            let el = <HTMLElement>e.currentTarget;
            if (el.hasAttribute("disabled")) return;

            if (!el.classList.contains("active"))
                telemetry.track("Format DAX: Filter Errors");

            el.toggleClass("active");
            this.showMeasuresWithErrorsOnly = el.classList.contains("active");
            this.deselectMeasures();
            
            this.applyFilters();
        });

        
        this.formatButton.addEventListener("click", e => {
            e.preventDefault();
            
            if (!this.canFormat) return;

            let el = <HTMLElement>e.currentTarget;
            if (el.hasAttribute("disabled")) return;

            this.format();
        });

        this.element.addLiveEventListener("click", ".show-data-usage", (e, element) => {
            e.preventDefault();
            this.showDataUsageDialog();
        });

        this.element.addLiveEventListener("click", ".manual-analyze", (e, element) => {
            e.preventDefault();
            if (element.hasAttribute("disabled")) return;

            let alert = new Confirm("analyze-measures");
            alert.show(i18n(strings.daxFormatterAnalyzeConfirm))
                .then((response: DialogResponse) => {
                    if (response.action == "ok") {

                        element.toggleAttr("disabled", true);
                        element.innerHTML = Loader.html(false);
                        
                        this.generateFormattedPreview(this.formattableMeasures);

                        telemetry.track("Format DAX: Analyze");
                    }
                });
        });


        this.previewPane.on("size.change", (sizes: number[]) =>{
            optionsController.update("customOptions.sizes.formatDax", sizes);
            this.currentEditor.editor.refresh();
            this.formattedEditor.editor.refresh();
        });

        this.previewPane.on("mode.change", (mode: MultiViewPaneMode) =>{
            optionsController.update("customOptions.formatting.previewLayout", mode);
        });

        this.currentEditor.on("zoom.change", (zoom: number) => {
            this.formattedEditor.updateZoom(zoom, false);
            optionsController.update("customOptions.editor.zoom", zoom);
        });
        this.currentEditor.on("wrapping.change", (wrapping: boolean) => {
            this.formattedEditor.updateWrapping(wrapping, false);
            optionsController.update("customOptions.editor.wrapping", wrapping);
        });
        this.currentEditor.on("whitespaces.change", (whitespaces: boolean) => {
            this.formattedEditor.toggleHiddenCharacters(whitespaces, false);
            optionsController.update("customOptions.editor.whitespaces", whitespaces);
        });
        this.formattedEditor.on("zoom.change", (zoom: number) => {
            this.currentEditor.updateZoom(zoom, false);
            optionsController.update("customOptions.editor.zoom", zoom);
        });
        this.formattedEditor.on("wrapping.change", (wrapping: boolean) => {
            this.currentEditor.updateWrapping(wrapping, false)
            optionsController.update("customOptions.editor.wrapping", wrapping);
        });
        this.formattedEditor.on("whitespaces.change", (whitespaces: boolean) => {
            this.currentEditor.toggleHiddenCharacters(whitespaces, false);
            optionsController.update("customOptions.editor.whitespaces", whitespaces);
        });

        this.element.addLiveEventListener("click", ".gen-preview", (e, element) => {
            e.preventDefault();
            this.generateFormattedPreview([this.activeMeasure]);

            telemetry.track("Format DAX: Preview");
        });

        this.element.addLiveEventListener("click", ".gen-preview-all", (e, element) => {
            e.preventDefault();
            this.generateFormattedPreview(this.formattableMeasures);

            telemetry.track("Format DAX: Preview All");
        });

        this.element.addLiveEventListener("change", ".automatic-preview", (e, element) => {
            e.preventDefault();
            optionsController.update("customOptions.formatting.preview", (<HTMLInputElement>element).checked);
            // Leave the user a moment to turn it off again.
            window.setTimeout(() => {
                this.maybeAutoGenerateFormattedPreview();
            }, 300);
        });

        optionsController.on(DaxFormatterScene.PREVIEW_OPTION_EVENTS, () => this.maybeAutoGenerateFormattedPreview());
        optionsController.on("customOptions.formatting.daxFormatter.includeTimeIntelligence.change", () => {
            if (!this.isTabClosed)
                this.update();
        });
    }

    showDataUsageDialog() {
        const dialog = new Alert("data-usage", i18n(strings.dataUsageTitle));
        let html = `
            <img src="images/dax-formatter${themeController.isDark ? "-dark" : ""}.svg">
            ${i18n(strings.dataUsageMessage)}
            <p><span class="link" href="https://www.daxformatter.com">www.daxformatter.com</span></p>
        `;
        dialog.show(html);

        telemetry.track("Data Usage Dialog");
    }
    
    applyFilters() {
        if (!this.table) return;

        // Set the filters together, because the table sorts and draws its rows again each time that they change.
        const filters: any[] = [{ field: (measure: TabularMeasure) => this.measuresFilter(measure) }];
        if (this.searchBox.value)
            filters.push({ field: "name", type: "like", value: this.searchBox.value });
        this.table.setFilter(filters);
    }

    measuresFilter(measure: TabularMeasure): boolean {

        // Error filter
        if (this.showMeasuresWithErrorsOnly) {
            const status = this.doc.analizeMeasure(measure);
            if (status == MeasureStatus.Formatted)
                return false;
        }

        return true;
    }

    formatWithDaxFormatter() {

        if (!this.activeMeasure) return;

        const fx = `${this.activeMeasure.name} = ${this.activeMeasure.expression}`;
        const formatRegion = optionsController.options.customOptions.formatting.region;
        const formatLine = (optionsController.options.customOptions.formatting.daxFormatter.lineStyle == DaxFormatterLineStyle.LongLine ? "long" : "short");
        const formatSpacing = (optionsController.options.customOptions.formatting.daxFormatter.spacingStyle == DaxFormatterSpacingStyle.SpaceAfterFunction ? "" : "true");

        let queryString = `fx=${encodeURIComponent(fx)}&r=${formatRegion}&s=${formatSpacing}&l=${formatLine}${themeController.isDark ? "&dark=1" : ""}&cache=${new Date().getTime()}`;

        const address = `https://www.daxformatter.com/?${queryString}`;
        if (address.length <= DaxFormatterScene.MAX_ADDRESS_LENGTH)
            app.openLink(address);
        else
            new Alert("measure-too-long", i18n(strings.openWithDaxFormatterCtrlTitle)).show(i18n(strings.daxFormatterMeasureTooLong));

        telemetry.track("Format with DAX Formatter");
    }


}
