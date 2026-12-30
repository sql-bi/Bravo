/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Tabulator } from 'tabulator-tables';
import { CsvOptions, ExportFormat } from '../controllers/host';
import { OptionsStore } from '../controllers/options';
import { PageType } from '../controllers/page';
import { ContextMenu } from '../helpers/contextmenu';
import { OptionStruct, OptionType, Renderer } from '../helpers/renderer';
import { Dic, Utils, _ } from '../helpers/utils';
import { host, telemetry } from '../main';
import { Doc, DocType } from '../model/doc';
import { tabulatorTextTooltip } from '../model/extend-tabulator';
import { I18n, i18n } from '../model/i18n';
import { PBIDesktopReport } from '../model/pbi-report';
import { strings } from '../model/strings';
import { TabularTable } from '../model/tabular';
import { ErrorScene } from './scene-error';
import { ExportedScene } from './scene-exported';
import { ExportingScene } from './scene-exporting';
import { DocScene } from './scene-doc';

interface ExportSettings {
    format: ExportFormat
    createExportSummary: boolean
    encoding: string
    delimiter: string
    customDelimiter: string
    quoteStringFields: boolean
}

// The characters that can't be a custom delimiter, as in Bravo 1.x. "Tab" is an option of its own.
const InvalidDelimiters = /[\s"\\]/;

// The host exports only the first rows of a larger table to Excel.
const MaxExcelRowCount = 1_000_000;

export class ExportDataScene extends DocScene {

    table: Tabulator;
    searchBox: HTMLInputElement;
    exportButton: HTMLElement;
    config: OptionsStore<ExportSettings>;

    get canExport(): boolean {
        // Exporting the data of a dataset isn't available yet.
        return !this.doc.orphan && this.doc.type != DocType.dataset;
    }

    constructor(id: string, container: HTMLElement, doc: Doc, type: PageType) {
        super(id, container, [doc.name, i18n(strings.ExportData)], doc, type, true); 

        this.element.classList.add("export-data");
        this.config = new OptionsStore<ExportSettings>({
            format: ExportFormat.excel,
            createExportSummary: true,
            encoding: "utf8",
            delimiter: "",
            customDelimiter: "",
            quoteStringFields: false
        });
    }

    render() {
        if (!super.render()) return false;

        let html = `
            <div class="summary">
                <p></p>
            </div>
            <div class="cols">
                <div class="col coll">
                    <div class="toolbar">
            
                        <div class="search">
                            <input type="search" placeholder="${i18n(strings.searchTablePlaceholder)}" class="disable-if-empty">
                        </div>
                    </div>

                    <div class="table"></div>

                </div>
                <div class="col colr">
                    
                    <div class="export-options">
                        <div class="menu">
                            <div class="item selected">
                                <span class="name">${i18n(strings.exportDataOptions)}</span>
                                <span class="selector"></span>
                            </div>
                        </div>

                        <div class="options"></div>
                    </div>

                </div>
            </div>
            <div class="scene-action">
                
                <div class="do-export button disable-on-syncing" disabled>${i18n(strings.exportDataExport)}</div>
            </div>
        `;
        this.body.insertAdjacentHTML("beforeend", html);
        
        this.searchBox = <HTMLInputElement>_(".search input", this.body);

        this.exportButton = _(".do-export", this.body);

        let optionsStruct: OptionStruct[] = [
            {
                option: "format",
                icon: "file",
                name: i18n(strings.exportDataExportAs),
                description: i18n(strings.exportDataExportAsDesc),
                bold: true,
                type: OptionType.select,
                values: [
                    [ExportFormat.excel, i18n(strings.exportDataTypeXLSX)],
                    [ExportFormat.csv, i18n(strings.exportDataTypeCSV)]
                ],
                onChange: () => {
                    this.updateCustomDelimiter();
                    // Only an export to Excel warns about the tables with too many rows.
                    this.table?.redraw(true);
                }
            },
            {
                option: "createExportSummary",
                parent: "format",
                name: i18n(strings.exportDataExcelCreateExportSummary),
                description: i18n(strings.exportDataExcelCreateExportSummaryDesc),
                type: OptionType.switch,
                toggledBy: {
                    option: "format",
                    value: ExportFormat.excel
                }
            },
            {
                option: "encoding",
                parent: "format",
                name: i18n(strings.exportDataCSVEncoding),
                description: i18n(strings.exportDataCSVEncodingDesc),
                type: OptionType.select,
                toggledBy: {
                    option: "format",
                    value: ExportFormat.csv
                },
                values: [
                    ["utf8", "UTF-8"],
                    ["utf16", "UTF-16"],
                ]
            },
            {
                option: "delimiter",
                parent: "format",
                name: i18n(strings.exportDataCSVDelimiter),
                description: i18n(strings.exportDataCSVDelimiterDesc),
                type: OptionType.select,
                toggledBy: {
                    option: "format",
                    value: ExportFormat.csv
                },
                values: [
                    ["", i18n(strings.exportDataCSVDelimiterSystem)],
                    [",", i18n(strings.exportDataCSVDelimiterComma)],
                    [";", i18n(strings.exportDataCSVDelimiterSemicolon)],
                    ["{tab}", i18n(strings.exportDataCSVDelimiterTab)],
                    ["{custom}", i18n(strings.exportDataCSVDelimiterOther)]
                ]
            },
            {
                option: "customDelimiter",
                parent: "format",
                name: i18n(strings.exportDataCSVCustomDelimiter),
                attributes: `placeholder="${i18n(strings.exportDataCSVDelimiterPlaceholder)}" maxlength="1"`,
                toggledBy: {
                    option: "delimiter",
                    value: "{custom}"
                },
                type: OptionType.text
            },
            {
                option: "quoteStringFields",
                parent: "format",
                name: i18n(strings.exportDataCSVQuote),
                description: i18n(strings.exportDataCSVQuoteDesc),
                type: OptionType.switch,
                toggledBy: {
                    option: "format",
                    value: ExportFormat.csv
                }
            }
        ];

        optionsStruct.forEach(struct => {
            Renderer.Options.render(struct, _(".options", this.body), this.config);
        });

        this.update();
        
        this.listen();
    }

    update() {
        if (!super.update()) return false;

        this.updateTable();
        this.updateExportButton();

        const exportableCount = this.doc.model.tables.filter(table => this.isExportable(table)).length;
        _(".summary p", this.element).innerHTML = i18n(strings.exportDataSummary, {count: exportableCount});
    }

    listen() {
        this.searchBox.addEventListener("input", () => {
            this.table?.setFilter(this.searchFilters);
        });

        this.searchBox.addEventListener('contextmenu', e => {
            e.preventDefault();

            let el = <HTMLInputElement>e.currentTarget;
            if (el.hasAttribute("disabled")) return;

            let selection = el.value.substring(el.selectionStart, el.selectionEnd);
            ContextMenu.editorContextMenu(e, selection, el.value, el);
        });


        const delimiterBox = <HTMLInputElement>_("#customdelimiter .listener", this.body);
        delimiterBox.addEventListener("input", () => {
            // Put the last valid character back. Unlike a check of the keys, this also works when the user pastes.
            if (InvalidDelimiters.test(delimiterBox.value))
                delimiterBox.value = this.config.options.customDelimiter;
            this.config.update("customDelimiter", delimiterBox.value);
        });

        this.exportButton.addEventListener("click", e => {
            e.preventDefault();
            
            if (!this.canExport) return;

            let el = <HTMLElement>e.currentTarget;
            if (el.hasAttribute("disabled")) return;

            this.export();
        });
    }

    updateTable() {

        this.table?.destroy();

        let columns: Tabulator.ColumnDefinition[] = [];
        if (this.canExport) {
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
                width: 40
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
                const table = <TabularTable>cell.getData();
                const warning = this.getWarning(table);
                const icon = (warning ? "alert" : (table.isDateTable ? "type-date-table" : "type-table"));

                return `<div class="icon-${icon}" title="${warning}"></div>`;
            }, 
            sorter: (a, b, aRow, bRow, column, dir, sorterParams) => {
                const tableA = <TabularTable>aRow.getData();
                const tableB = <TabularTable>bRow.getData();
                a = `${this.isExportable(tableA) ? "_" : ""}${tableA.name}`;
                b = `${this.isExportable(tableB) ? "_" : ""}${tableB.name}`;
                return String(a).toLowerCase().localeCompare(String(b).toLowerCase());
            }
        });

        columns.push({ 
            field: "name", 
            tooltip: tabulatorTextTooltip,
            title: i18n(strings.tableColTable),
            cssClass: "column-name",
            bottomCalc: this.canExport ? "count" : null,
            bottomCalcFormatter: cell=> i18n(strings.tableSelectedCount, {count: this.getSelectedData().length})
        });

        columns.push({ 
            field: "rowsCount",
            width: 100, 
            title: i18n(strings.tableColRows),
            hozAlign:"right",
            formatter: (cell)=>Utils.Format.compress(cell.getValue()), 
            bottomCalc: this.canExport ? "sum" : null,
            bottomCalcFormatter: cell => {
                let sum = 0;
                this.getSelectedData().forEach((table: TabularTable) => {
                    sum += table.rowsCount;
                });
                return (sum ? Utils.Format.compress(sum) : "");
            }
        });

        columns.push({ 
            field: "size", 
            title: i18n(strings.tableColSize), 
            hozAlign:"right",
            width: 100,
            sorter: "number", 
            formatter: cell=>{   
                let value = cell.getValue();
                return (Utils.Obj.isSet(value) ? Utils.Format.bytes(value, I18n.instance.locale.locale) : "N/A");
            },
            bottomCalc: this.canExport ? "sum" : null,
            bottomCalcFormatter: cell => {
                let sum = 0;
                this.getSelectedData().forEach((table: TabularTable) => {
                    sum += table.size;
                });
                return (sum ? Utils.Format.bytes(sum, I18n.instance.locale.locale) : "");
            }
        });

        const tableConfig: Tabulator.Options = {
            maxHeight: "100%",
            selectableRows: true,
            selectableRowsCheck: row => this.isExportable(row.getData()),
            layout: "fitColumns",
            placeholder: " ", // This fixes scrollbar appearing with empty tables
            initialSort:[
                {column: "name", dir: "asc"}, 
            ],
            initialFilter: this.searchFilters,
            rowFormatter: row => {
                try { //Bypass calc rows
                    if ((<any>row)._row && (<any>row)._row.type == "calc") return;

                    const table = <TabularTable>row.getData();
                    if (table) {
                        let element = row.getElement();
                        if (!this.isExportable(table))
                            element.classList.add("row-disabled");
                        if (table.isHidden)
                            element.classList.add("row-hidden");
                    }
                }catch(ignore){}
            },
            columns: columns,
            data: this.doc.model.tables
        };

        this.table = new Tabulator(`#${this.element.id} .table`, tableConfig);

        this.table.on("rowSelectionChanged", (data: any[], rows: Tabulator.RowComponent[]) =>{
            // The checkbox in the header also selects the tables that can't be exported. Deselecting them raises this
            // event again.
            const otherRows = rows.filter(row => !this.isExportable(row.getData()));
            if (otherRows.length) {
                this.table.deselectRow(<any>otherRows);
                return;
            }

            this.table.recalc();
            this.updateExportButton();
        });
    }

    // The renderer shows and hides an option that depends on one other option, but this one depends on two.
    updateCustomDelimiter() {
        const options = this.config.options;
        const isVisible = (options.format == ExportFormat.csv && options.delimiter == "{custom}");
        _("#customdelimiter", this.body).toggle(isVisible);
    }

    updateExportButton() {
        this.toggleDisabled(this.exportButton, !this.canExport || !this.getSelectedData().length);
    }

    getSelectedData(): TabularTable[] {
        return (this.table ? this.table.getSelectedData() : []);
    }
    
    isExportable(table: TabularTable): boolean {
        return table.hasColumns && table.isQueryable;
    }

    // Returns why a table can't be exported, or only in part. Returns an empty string if it can be exported completely.
    getWarning(table: TabularTable): string {
        if (!table.hasColumns)
            return i18n(strings.exportDataNoColumns);
        if (!table.isQueryable)
            return i18n(strings.exportDataNotQueryable);

        return (table.rowsCount > this.maxRowCount ? i18n(strings.exportDataTruncated) : "");
    }

    get maxRowCount(): number {
        return (this.config.options.format == ExportFormat.excel ? MaxExcelRowCount : Infinity);
    }

    get searchFilters(): Tabulator.Filter[] {
        const text = this.searchBox.value;
        return (text ? [{ field: "name", type: "like", value: text }] : []);
    }

    get csvOptions(): CsvOptions {
        const options = this.config.options;
        const characters: Dic<string> = {
            "{tab}": "\t",
            "{custom}": options.customDelimiter
        };
        const delimiter = characters[options.delimiter] ?? options.delimiter;

        return {
            encoding: options.encoding,
            // An empty custom delimiter means "Automatic" too.
            delimiter: delimiter || undefined,
            quoteText: options.quoteStringFields
        };
    }

    async export() {
        if (!this.canExport) return;

        const tables = this.getSelectedData();
        if (!tables.length) return;

        const format = this.config.options.format;
        telemetry.track("Export", { "Count": tables.length, "Type": format == ExportFormat.excel ? "Xlsx" : "Csv" });

        const abortController = this.doc.createAbortController();
        const exportingScene = new ExportingScene(Utils.DOM.uniqueId(), this.element.parentElement, tables, this.maxRowCount, () => {
            abortController.abort();
        });
        this.push(exportingScene);

        try {
            const dataExport = await this.createExport(format, tables, abortController.signal);
            if (!dataExport) {
                exportingScene.pop();
                return;
            }

            exportingScene.follow(dataExport);
            const exportedTables = await host.runExport(dataExport, abortController.signal);
            this.splice(new ExportedScene(Utils.DOM.uniqueId(), this.element.parentElement, dataExport, format, exportedTables));

        } catch (error) {
            if (error.requestAborted) return;

            this.splice(new ErrorScene(Utils.DOM.uniqueId(), this.element.parentElement, error, true));

        } finally {
            exportingScene.unfollow();
        }
    }

    // Asks the user where to export the tables. Returns null if the user cancels.
    createExport(format: ExportFormat, tables: TabularTable[], signal: AbortSignal) {
        const report = <PBIDesktopReport>this.doc.sourceData;
        const tableNames = tables.map(table => table.name);
        if (format == ExportFormat.csv)
            return host.createCsvExport(report, tableNames, this.csvOptions, signal);

        return host.createExcelExport(report, tableNames, { includeSummary: this.config.options.createExportSummary }, signal);
    }

}
