/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dic, Utils, _, __ } from '../helpers/utils';
import { host, optionsController, telemetry } from '../main';
import { DateTablesRequest } from '../controllers/host';
import { DateConfiguration } from '../model/dates';
import { Doc } from '../model/doc';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { PBIDesktopReport } from '../model/pbi-report';
import { AppError } from '../model/exceptions';
import { tabulatorTextColumn } from '../model/extend-tabulator';
import { ErrorScene } from './scene-error';
import { LoaderScene } from './scene-loader';
import { SuccessScene } from './scene-success';
import { ChangeType, ColumnChanges, ModelChanges, SampleRow, TableChanges } from '../model/model-changes';
import { Loader } from '../helpers/loader';
import { Branch, BranchType, PlainTreeFilter, TabularBrowser } from './tabular-browser';
import { daxName } from '../model/tabular';
import { Tabulator } from 'tabulator-tables';
import { DocScene } from './scene-doc';
import { PageType } from '../controllers/page';
import { DaxEditor } from './dax-editor';
import { Menu, MenuItem } from './menu';
import Split, { SplitObject } from "split.js";

interface PreviewData {
    table?: SampleRow[],
    expression?: string
}

export class ManageDatesPreviewScene extends DocScene {

    dateConfiguration: DateConfiguration;
    request: DateTablesRequest;
    onApplyCanceled: ()=>void;
    abortController: AbortController;

    previews: Dic<PreviewData> = {};
    activeBranches: Dic<Branch> = {};
    browsers: Dic<TabularBrowser> = {};

    treeMenu: Menu;
    previewMenu: Menu;
    expressionEditor: DaxEditor;
    sampleTable: Tabulator;

    constructor(id: string, container: HTMLElement, path: string[], doc: Doc, type: PageType, dateConfiguration: DateConfiguration, request: DateTablesRequest, onApplyCanceled: ()=>void) {
        super(id, container, [...path, i18n(strings.manageDatesPreview)], doc, type, false, ()=>{
            this.abortController.abort();
        }); 

        this.element.classList.add("manage-dates-preview");
        this.dateConfiguration = dateConfiguration;
        this.request = request;
        this.onApplyCanceled = onApplyCanceled;
        this.abortController = doc.createAbortController();
    }

    render() {
        super.render();
            
        this.generatePreview();

        return true;
    }

    generatePreview() {

        let loader = new Loader(this.body, true, true);
        host.previewDates(<PBIDesktopReport>this.doc.sourceData, this.request, this.abortController.signal)
            .then(changes => {
                if (this.destroyed) return;

                loader.remove();

                this.loadSampleData(changes)
                this.renderPreview(changes);
            })
            .catch((error: AppError) => {
                if (error.requestAborted) return;

                let errorScene = new ErrorScene(Utils.DOM.uniqueId(), this.element.parentElement, error, true);
                this.splice(errorScene);
            });
    }

    getGroups(changes: ModelChanges): [ChangeType, TableChanges[]][] {
        return [
            [ChangeType.Modified, changes.modifiedTables],
            [ChangeType.Deleted, changes.removedTables]
        ];
    }

    convertTablesAndColumnsChangesToBranches(changes: ModelChanges): Branch[] {

        let branches: Dic<Branch> = {};
        
        this.getGroups(changes).forEach(([groupAttribute, tables]) => {
            tables.forEach(table => {

                let tableAttribute = groupAttribute;

                if (table.columns.length || table.hierarchies.length) {
                    if (!(table.name in branches)) {

                        if (tableAttribute == ChangeType.Modified) {
                            if (this.doc.model.tables.findIndex(t => t.name === table.name) < 0)
                                tableAttribute = ChangeType.Added;
                        }

                        branches[table.name] = {
                            id: table.name,
                            name: table.name,
                            type: BranchType.Table,
                            dataType: "table",  //table.isDateTable ? "date-table" : "table",
                            isHidden: table.isHidden,
                            attributes: tableAttribute,
                            _children: []
                        };

                    } else {

                        branches[table.name].attributes = ChangeType.Modified; // If the table exists in both groups it must be labeled as modified
                    }
                    
                    table.columns.forEach(column => {

                        let id = daxName(table.name, column.name);

                        let columnAttribute = tableAttribute;
                        if (columnAttribute == ChangeType.Modified) {
                            if (this.doc.model.columns.findIndex(c => c.name === id) < 0)
                                columnAttribute = ChangeType.Added;
                        }
                        
                        branches[table.name]._children.push({
                            id: id,
                            name: column.name,
                            type: BranchType.Column,
                            isHidden: column.isHidden,
                            dataType: (column.dataType ? column.dataType.toLowerCase() : ""),
                            attributes: columnAttribute
                        });
                    });

                    table.hierarchies.forEach(hierarchy => {

                        let hierarchyAttribute = tableAttribute;
                        let id = daxName(table.name, `Hierarchy[${hierarchy.name}]`);

                        let hierarchyChildren: Branch[] = [];
                        hierarchy.levels.forEach(level => {

                            let hierarchyColumns = table.columns.filter(c => c.name == level);
                            let column: ColumnChanges = (hierarchyColumns.length ? hierarchyColumns[0] : {
                                name: level,
                                isHidden: false
                            });
                            
                            hierarchyChildren.push({
                                id: daxName(table.name, column.name),
                                name: level,
                                type: BranchType.Column,
                                isHidden: column.isHidden,
                                isInactive: hierarchyColumns.length == 0,
                                attributes: hierarchyAttribute,
                                dataType: ""
                            });
                        });

                        branches[table.name]._children.push({
                            id: id,
                            name: hierarchy.name,
                            type: BranchType.Hierarchy,
                            isHidden: hierarchy.isHidden,
                            isInactive: true,
                            dataType: "hierarchy",
                            attributes: hierarchyAttribute,
                            _children: hierarchyChildren
                        });
                    });
                }
            });
        });

        return Object.values(branches);
    }

    convertMeasuresChangesToBranches(changes: ModelChanges): Branch[] {

        let branches: Dic<Branch> = {};

        // A model can have thousands of measures, and each one can get dozens of new ones, so look everything up by name.
        const measureNames = new Set(this.doc.measures.map(measure => daxName(measure.tableName, measure.name)));
        const folderBranches = new Map<string, Branch[]>();
        
        this.getGroups(changes).forEach(([groupAttribute, tables]) => {
            tables.forEach(table => {

                if (table.measures.length) {
                    const existingMeasures = this.doc.measures.filter(measure => measure.tableName === table.name);
                    const existingFolders = [...new Set(existingMeasures.map(measure => measure.displayFolder))];

                    if (!(table.name in branches)) {

                        branches[table.name] = {
                            id: table.name,
                            name: table.name,
                            type: BranchType.Table,
                            dataType: "table", //table.isDateTable ? "date-table" : "table",
                            isHidden: table.isHidden,
                            isInactive: true,
                            attributes: ChangeType.Modified, //We don't delete tables with this feature
                            _children: []
                        };

                    } else {

                        branches[table.name].attributes = ChangeType.Modified; // If the table exists in both groups it must be labeled as modified
                    }

                    table.measures.forEach(measure => {

                        let folders = (measure.displayFolder ? measure.displayFolder.split("\\") : []);
                
                        let path = "";
                        let b = branches[table.name]._children;
                        folders.forEach(folder => {

                            if (path != "") path += "\\";
                            path += folder;

                            if (folder.trim() == "" || !b) return;
                            
                            const folderKey = daxName(table.name, path);
                            const folderBranch = folderBranches.get(folderKey);
                            if (folderBranch) {
                                b = folderBranch;
                            } else {
                                let folderAttributes = groupAttribute;
                                const pathExistsInOtherMeasures = existingFolders.some(folder => folder.startsWith(path));
                                if (pathExistsInOtherMeasures) {
                                    if (folderAttributes == ChangeType.Deleted)
                                        folderAttributes = ChangeType.Modified;
                                } else {
                                    if (folderAttributes == ChangeType.Modified)
                                        folderAttributes = ChangeType.Added;
                                }

                                b.push({
                                    id: daxName(table.name, `Folder[${folder}]`),
                                    name: folder,
                                    type: BranchType.Folder,
                                    isHidden: false,
                                    isInactive: true,
                                    dataType: "folder",
                                    attributes: folderAttributes,
                                    _children: []
                                });
                                b = b[b.length - 1]._children;
                                folderBranches.set(folderKey, b);
                            }
                            
                        });

                        let measureAttributes = groupAttribute;
                        if (measureAttributes == ChangeType.Modified) {
                            if (!measureNames.has(daxName(table.name, measure.name)))
                                measureAttributes = ChangeType.Added;
                        }

                        let id = daxName(table.name, measure.name);
                        b.push({
                            id: id,
                            name: measure.name,
                            type: BranchType.Measure,
                            isHidden: measure.isHidden,
                            isInactive: (measure.expression ? false : true),
                            dataType: "measure",
                            attributes: measureAttributes,
                        });
                    });
                }
            });
        });

        return Object.values(branches);
    }

    loadSampleData(changes: ModelChanges) {

        //Fix initial line carriage
        const fixCrLn = (expression: string) => expression.replace(/^\r?\n/, "");

        let previews: Dic<PreviewData> = {};

        this.getGroups(changes).forEach(([, tables]) => {
            tables.forEach(table => {

                if (table.sampleRows || table.expression) {
                    let key = table.name;
                    if (!(key in previews))
                        previews[key] = {};

                    if (table.sampleRows) 
                        previews[key].table = table.sampleRows;
                    if (table.expression)
                        previews[key].expression = fixCrLn(table.expression);
                }
                
                if (table.sampleRows) {
                    table.columns.forEach(column => {
                        let key = daxName(table.name, column.name);
                        if (!(key in previews))
                            previews[key] = {};

                        previews[key].table = table.sampleRows.map(row => ({ [column.name]: row[column.name] }));
                    });
                }

                table.measures.forEach(measure => {
                    if (measure.expression) {
                        let key = daxName(table.name, measure.name);
                        if (!(key in previews))
                            previews[key] = {};

                        previews[key].expression = fixCrLn(measure.expression);
                    }
                });
            });
        });

        this.previews = previews;
    }

    renderPreview(changes: ModelChanges) {

        let hasHolidays = this.hasHolidays(changes);
        let hasTimeIntelligence = this.hasTimeIntelligence(changes);

        let html = `
            <div class="cols">
                <div class="coll browser-pane">
                </div>
                <div class="colr preview-pane">
                    <div class="preview-pane-content"></div>
                </div>
            </div>
            <div class="scene-action">
                <div class="backup-reminder">
                    <div class="icon icon-info"></div>
                    <p>${i18n(strings.backupReminder)}</p>
                </div>
                <div class="do-proceed button enable-if-editable" ${this.canEdit ? "" : "disabled"}>${i18n(strings.manageDatesApplyCtrlTitle)}</div>
            </div>
        `;
        this.body.insertAdjacentHTML("beforeend", html); 

        _(".do-proceed", this.body).addEventListener("click", e => {
            e.preventDefault();

            if (!this.canEdit) return;

            this.applyChanges();
        });

        let treeMenuItems: Dic<MenuItem> = {
            "date-tree": {
                name: i18n(hasHolidays ? strings.manageDatesMenuPreviewTreeDateHolidays : strings.manageDatesMenuPreviewTreeDate),
                onRender: element => {
                    element.insertAdjacentHTML("beforeend", `
                        <div class="columns-browser changes-browser"></div>
                    `);
                },
                onChange: element => {
                    this.selectOnMenuChange(".columns-browser");
                }
            },
        };

        if (hasTimeIntelligence)
            treeMenuItems["tm-tree"] = {
                name: i18n(strings.manageDatesMenuPreviewTreeTimeIntelligence),
                onRender: element => {
                    element.insertAdjacentHTML("beforeend", `
                        <div class="measures-browser changes-browser"></div>
                    `);
                },
                onChange: element => {
                    this.selectOnMenuChange(".measures-browser");
                }
            };

        this.treeMenu = new Menu("tree-menu", _(".browser-pane", this.body), treeMenuItems, false);

        this.previewMenu = new Menu("preview-menu", _(".preview-pane-content", this.body), <Dic<MenuItem>>{
            "sample-preview": {
                name: i18n(strings.manageDatesMenuPreviewTable),
                onRender: element => {
                    element.insertAdjacentHTML("beforeend", `
                        <div class="table-preview"></div>
                    `);
                }
            },
            "expression-preview": {
                name: i18n(strings.manageDatesMenuPreviewCode),
                onRender: element => {
                    this.expressionEditor = new DaxEditor(Utils.DOM.uniqueId(), element, optionsController.options.customOptions.editor.zoom, optionsController.options.customOptions.editor.wrapping, optionsController.options.customOptions.editor.whitespaces);
                },
                onChange: (element: HTMLElement) => {
                    if (this.expressionEditor)
                        this.expressionEditor.editor.refresh();
                }
            }
        }, false);

        this.expressionEditor.on("zoom.change", (zoom: number) => {
            optionsController.update("customOptions.editor.zoom", zoom);
        });
        this.expressionEditor.on("wrapping.change", (wrapping: boolean) => {
            optionsController.update("customOptions.editor.wrapping", wrapping);
        });
        this.expressionEditor.on("whitespaces.change", (whitespaces: boolean) => {
            optionsController.update("customOptions.editor.whitespaces", whitespaces);
        });

        this.renderBrowser(".columns-browser", this.convertTablesAndColumnsChangesToBranches(changes), PlainTreeFilter.ParentOnly);
        if (hasTimeIntelligence)
            this.renderBrowser(".measures-browser", this.convertMeasuresChangesToBranches(changes), PlainTreeFilter.LastChildrenOnly);

        Split([`#${this.element.id} .browser-pane`, `#${this.element.id} .preview-pane`], {
            sizes: optionsController.options.customOptions.sizes.manageDatesPreview,  
            minSize: [270, 400],
            gutterSize: 20,
            
            direction: "horizontal",
            cursor: "ew-resize",
            onDragEnd: sizes => {
                for (let key in this.browsers) {
                    this.browsers[key].redraw();
                }
                optionsController.update("customOptions.sizes.manageDatesPreview", sizes);
            }
        });
    }

    async applyChanges() {

        telemetry.track("Manage Dates: Apply");

        const container = this.element.parentElement;
        const abortController = this.doc.createAbortController();
        this.push(new LoaderScene(Utils.DOM.uniqueId(), container, i18n(strings.manageDatesCreatingTables), () => {
            abortController.abort();
            this.onApplyCanceled();
        }));

        try {
            await host.applyDates(<PBIDesktopReport>this.doc.sourceData, this.request, abortController.signal);

            // A synchronization that is already running may have read the model before the update.
            this.doc.updateCount++;
            this.trigger("sync");
            this.splice(new SuccessScene(Utils.DOM.uniqueId(), container, i18n(strings.manageDatesSuccessSceneMessage)));

        } catch (error) {
            // After a cancellation the preview is still valid.
            if (error.requestAborted) return;

            this.splice(new ErrorScene(Utils.DOM.uniqueId(), container, error, true));
        }

        // The success and error pages both go back to the options, not to this preview.
        this.close();
    }

    hasHolidays(changes: ModelChanges): boolean {

        const { holidaysEnabled, holidaysTableName, holidaysDefinitionTableName } = this.request.options;
        const tables = [...changes.modifiedTables, ...changes.removedTables];

        return (this.dateConfiguration.holidaysAvailable && holidaysEnabled) ||
            tables.some(table => table.name == holidaysTableName || table.name == holidaysDefinitionTableName);
    }

    hasTimeIntelligence(changes: ModelChanges): boolean {

        const tables = [...changes.modifiedTables, ...changes.removedTables];

        return (this.dateConfiguration.timeIntelligenceAvailable && this.request.options.timeIntelligenceEnabled) ||
            tables.some(table => table.measures.length > 0);
    }

    renderBrowser(selector: string, data: Branch[], plainTree: PlainTreeFilter) {
        let browser = new TabularBrowser(Utils.DOM.uniqueId(), _(selector, this.body), data, {
            selectable: false, 
            search: true,
            activable: true,
            noBorders: true,
            toggableTree: plainTree,
            placeholder: i18n(strings.manageDatesBrowserPlaceholder),
            additionalColumns: [
                { 
                    field: "attributes", 
                    headerSort: false,
                    resizable: false,
                    cssClass: "change-attribute",
                    width: 40,
                    hozAlign: "center",
                    formatter: (cell) => {
                        const item = <Branch>cell.getData();
                        if (Utils.Obj.isSet(item.attributes)) {
                            let statusText = ChangeType[item.attributes];
                            return `<span class="status-${statusText}" title="${i18n((<any>strings)[`changeStatus${statusText}Title`])}">${i18n((<any>strings)[`changeStatus${statusText}`])}</span>`;
                        } else {
                            return "";
                        }
                    }
                }
            ],
            rowFormatter: (item, element) => {
                if (Utils.Obj.isSet(item.attributes)) {
                    let statusText = ChangeType[item.attributes];
                    element.classList.add(`row-status-${statusText}`);
                }
            }
        });       

        browser.on("click", (item: Branch)=>{
            this.select(item, selector);
        });

        browser.on("deactivate", ()=>{
            this.togglePreviewPane(false);
        });
        this.browsers[selector] = browser;
    }

    togglePreviewPane(toggle: boolean) {
        _(".preview-pane-content", this.body).toggle(toggle);
    }

    selectOnMenuChange(id: string) {
        if (this.activeBranches && (id in this.activeBranches)) {
            this.select(this.activeBranches[id], id);
        } else {
            this.togglePreviewPane(false);
        }
    }


    select(item: Branch, id: string) {
        let exists = (this.previews && (item.id in this.previews));
        this.togglePreviewPane(exists);

        if (exists) {
            this.activeBranches[id] = item;
            let preview = this.previews[item.id];
  
            let hasTable = ("table" in preview);
            let hasExpression = ("expression" in preview);

            this.previewMenu.disable("sample-preview", !hasTable);
            this.previewMenu.disable("expression-preview", !hasExpression);
            if (hasExpression) this.updateCode(preview.expression);
            if (hasTable) this.updateTable(preview.table);

            if (!(hasExpression && hasTable)) {
                if (hasExpression) this.previewMenu.select("expression-preview");
                else this.previewMenu.select("sample-preview");
            }
           
        }
    }

    updateCode(expression: string) {
        if (this.expressionEditor)
            this.expressionEditor.value = expression;
    }

    updateTable(data: any[]) {
        this.clearTable();

        let columnsCount = (data.length ? Object.keys(data[0]).length : 0);
        this.sampleTable = new Tabulator(`#${this.element.id} .table-preview`, {
            maxHeight: "100%",
            //layout: "fitDataTable",
            placeholder: " ", // This fixes scrollbar appearing with empty tables
            columnDefaults:{
                maxWidth: (columnsCount > 4 ? 100 : 1000),
                ...tabulatorTextColumn
            },
            autoColumns: true,
            data: data
        });
    }

    clearTable () {
        if (this.sampleTable) {
            this.sampleTable.destroy();
            this.sampleTable = null;
        }
    }

    destroy() {

        this.abortController.abort();
        this.previews = null;
        // The library of the lists keeps every list in memory until it's destroyed.
        Object.values(this.browsers).forEach(browser => browser.destroy());
        this.browsers = null;
        if (this.treeMenu)
            this.treeMenu.destroy();
        if (this.previewMenu)
            this.previewMenu.destroy();

        this.clearTable();
        if (this.expressionEditor)
            this.expressionEditor.destroy();

        super.destroy();
    }
}