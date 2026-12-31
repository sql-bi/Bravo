/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { host } from "../main";
import { DatasetContent, DatasetTableInfo, ModelInfo, ModelSource } from '../controllers/host';
import { Dic, Utils } from '../helpers/utils';
import { daxName, FormattedMeasure, PreviewOptions, TabularDatabaseFeature, TabularDatabaseFeatureUnsupportedReason, TabularDatabaseInfo, TabularMeasure } from './tabular';
import { deepEqual } from 'fast-equals';
import { DatasetMetadataAccess, PBIDataset, PBIDatasetName, PBIDatasetReference } from './pbi-dataset';
import { PBIDesktopReport } from './pbi-report';
import { AppError } from '../model/exceptions';
import { Md5 } from 'ts-md5/dist/md5';
import { i18n } from './i18n';
import { strings } from './strings';
import { Page, PageType } from '../controllers/page';

export enum DocType {
    vpax,
    pbix,
    dataset,
}
export enum MeasureStatus {
    NotAnalyzed,
    Formatted,
    NotFormatted,
    WithErrors
}
export class Doc {
    id: string;
    name: string; // The name as the user wrote it: always show it as text, never as markup
    type: DocType;
    workspaceName?: string; // Only for a dataset. Show it as text too
    sourceData: File | PBIDatasetReference | PBIDesktopReport;
    model: TabularDatabaseInfo;
    source: ModelSource;
    measures: TabularMeasure[];
    features: [TabularDatabaseFeature, TabularDatabaseFeatureUnsupportedReason];
    xmlaError: AppError | null = null; // The error from the XMLA endpoint of a dataset, if Bravo tried to use it and failed
    formattedMeasures: Dic<FormattedMeasure>;
    isObfuscated = false;
    lastSync: number;
    updateCount = 0; // How many times Bravo has written to the model
    private closing = new AbortController();

    isDirty = false;
    loaded = false;

    orphan: boolean;

    get empty(): boolean {
        return (!this.model || (!this.model.columns.length && !this.measures.length));
    }

    // The browser refuses to read a VPAX file that has changed, so there's never anything new to load.
    get canSync(): boolean {
        return this.type != DocType.vpax && !this.orphan;
    }

    constructor(name: string, type: DocType, sourceData: File | PBIDatasetReference | PBIDesktopReport) {
        this.name = name || i18n(strings.defaultTabName);
        this.type = type;
        this.sourceData = sourceData;
        this.id = Doc.getId(type, sourceData);
        
        this.orphan = false;
    }

    static getId(type: DocType, sourceData: File | PBIDatasetReference | PBIDesktopReport): string {
        if (sourceData) {
            switch (type) {
                case DocType.vpax:

                    let file = (<File>sourceData);
                    let hash = Md5.hashStr(file.name + file.lastModified + file.size);
                    return `${type}_${hash}`;

                case DocType.dataset:
                    // Until Bravo finds the dataset, its name takes the place of the ID.
                    return `${type}_${"id" in sourceData ? sourceData.id : JSON.stringify(sourceData)}`;

                case DocType.pbix:
                    return `${type}_${(<PBIDesktopReport>sourceData).id}`;
            }
        }
        return Utils.Text.uuid();
    }

    // Creates the controller that cancels an operation. Closing the tab cancels it too.
    createAbortController(): AbortController {
        const abortController = new AbortController();
        const { signal } = this.closing;
        // A timer can start an operation after the tab has been closed.
        if (signal.aborted)
            abortController.abort();
        else
            signal.addEventListener("abort", () => abortController.abort(), { signal: abortController.signal });

        return abortController;
    }

    close() {
        this.closing.abort();
    }

    // Finds the dataset, if Bravo knows only its name. From then on, the document has the ID of that dataset.
    async identify() {
        if (this.type != DocType.dataset || "id" in this.sourceData) return;

        this.sourceData = await host.findDataset(<PBIDatasetName>this.sourceData, this.closing.signal);
        this.id = Doc.getId(this.type, this.sourceData);
    }

    sync() {

        if (this.sourceData) {
            if (this.type == DocType.vpax) {
                return host.analyzeVpax(<File>this.sourceData)
                    .then(model => this.loadModel(model));

            } else if (this.type == DocType.dataset) {
                return this.read(() => host.analyzeDataset(<PBIDataset>this.sourceData, this.closing.signal))
                    .then(content => this.loadDataset(content));

            } else if (this.type == DocType.pbix) {

                return this.read(() => host.analyzeReport(<PBIDesktopReport>this.sourceData))
                    .then(model => this.loadModel(model));
            }
        }

        return new Promise((resolve, reject) => { 
            reject(AppError.InitFromResponseStatus(Utils.ResponseStatusCode.InternalError)); 
        });
    }

    // If Bravo writes to the model while it's being read, the result may have the old measures, so read it again.
    private async read<T>(analyze: () => Promise<T>): Promise<T> {
        const updateCount = this.updateCount;
        const content = await analyze();

        return (updateCount == this.updateCount ? content : this.read(analyze));
    }

    // Updates the name of the report or the dataset, which the user can change outside Bravo. Returns whether it's a new
    // name.
    rename(name: string): boolean {
        const oldName = this.name;
        this.name = name;

        return this.name != oldName;
    }

    private loadModel(model: ModelInfo) {
        this.model = Doc.toTabularDatabaseInfo(model);
        this.source = model.source;
        this.setMeasures(model.measures);
        this.isObfuscated = model.isObfuscated;
        this.features = this.getFeatures();
        this.loaded = true;
        this.lastSync = Date.now();
    }

    private loadDataset(content: DatasetContent) {
        const xmlaError = (content.problem ? AppError.InitFromProblem(content.problem) : null);
        // The endpoint may work again later, so keep the model that the pages already show.
        if (xmlaError && this.source) throw xmlaError;

        this.xmlaError = xmlaError;
        this.rename(content.name);
        this.workspaceName = content.workspaceName;
        this.model = (content.model ? Doc.toTabularDatabaseInfo(content.model) : Doc.createTablesOnlyModel(content.tables));
        this.source = content.model?.source;
        this.setMeasures(content.model?.measures ?? []);
        this.features = this.getDatasetFeatures(content.metadataAccess);
        this.loaded = true;
        this.lastSync = Date.now();
    }

    // Removes the previews only if a measure has changed: other changes, such as a data refresh, leave them valid. If
    // nothing has changed, the array stays the same too, and that's how a page can tell.
    private setMeasures(measures: TabularMeasure[]) {
        if (deepEqual(measures, this.measures)) return;

        this.measures = measures;
        this.formattedMeasures = {};
    }

    // What the pages can do with a report or with a VPAX file, and why they can't do the rest.
    private getFeatures(): [TabularDatabaseFeature, TabularDatabaseFeatureUnsupportedReason] {
        let manageDatesReason = TabularDatabaseFeatureUnsupportedReason.None;
        if (this.model.isForReportServer)
            manageDatesReason = TabularDatabaseFeatureUnsupportedReason.ManageDatesPBIDesktopModelOnly;
        else if (this.model.hasAutoDateTables)
            manageDatesReason = TabularDatabaseFeatureUnsupportedReason.ManageDatesAutoDateTimeEnabled;
        else if (!this.model.tables.length)
            manageDatesReason = TabularDatabaseFeatureUnsupportedReason.ManageDatesEmptyTableCollection;

        if (this.type == DocType.pbix) {
            let features = TabularDatabaseFeature.AnalyzeModelAll | TabularDatabaseFeature.FormatDaxAll | TabularDatabaseFeature.ExportDataAll;
            if (!manageDatesReason)
                features |= TabularDatabaseFeature.ManageDatesAll;

            return this.limitToReading(features, manageDatesReason);
        }

        let features = TabularDatabaseFeature.AnalyzeModelPage | TabularDatabaseFeature.FormatDaxPage;
        if (this.isObfuscated)
            features |= TabularDatabaseFeature.AnalyzeModelDeobfuscateVpax | TabularDatabaseFeature.FormatDaxDeobfuscateVpax;

        return [features, TabularDatabaseFeatureUnsupportedReason.MetadataOnly | manageDatesReason];
    }

    // What the pages can do with a dataset, and why they can't do the rest.
    private getDatasetFeatures(metadataAccess: DatasetMetadataAccess): [TabularDatabaseFeature, TabularDatabaseFeatureUnsupportedReason] {
        let manageDatesReason = TabularDatabaseFeatureUnsupportedReason.ManageDatesPBIDesktopModelOnly;
        if (!this.model.tables.length)
            manageDatesReason |= TabularDatabaseFeatureUnsupportedReason.ManageDatesEmptyTableCollection;

        if (metadataAccess == "granted") {
            const features = TabularDatabaseFeature.AnalyzeModelAll | TabularDatabaseFeature.FormatDaxAll | TabularDatabaseFeature.ExportDataAll;

            return this.limitToReading(features, manageDatesReason);
        }

        const reasons = {
            xmlaNotSupported: TabularDatabaseFeatureUnsupportedReason.XmlaEndpointNotSupported,
            xmlaDisabled: TabularDatabaseFeatureUnsupportedReason.XmlaEndpointDisabled,
            xmlaRefused: TabularDatabaseFeatureUnsupportedReason.XmlaEndpointRefused,
            writePermissionRequired: TabularDatabaseFeatureUnsupportedReason.WritePermissionRequired
        };

        return [TabularDatabaseFeature.ExportDataAll, reasons[metadataAccess] | manageDatesReason];
    }

    // Takes away the features that change the model, if it's read-only.
    private limitToReading(features: TabularDatabaseFeature, reason: TabularDatabaseFeatureUnsupportedReason): [TabularDatabaseFeature, TabularDatabaseFeatureUnsupportedReason] {
        return (this.model.isReadOnly
            ? [features & ~TabularDatabaseFeature.AllUpdateModel, reason | TabularDatabaseFeatureUnsupportedReason.ReadOnly]
            : [features, reason]);
    }

    // Creates the model of a dataset whose definition the user can't read. The sizes of its tables are unknown.
    private static createTablesOnlyModel(tables: DatasetTableInfo[]): TabularDatabaseInfo {
        return {
            size: 0,
            columnsCount: 0,
            unreferencedCount: 0,
            tables: tables.map(table => ({
                name: table.name,
                rowsCount: table.rowCount,
                isDateTable: table.isDateTable,
                hasColumns: table.hasColumns,
                isQueryable: true
            })),
            columns: []
        };
    }

    // Turns what the API returns into the model that the pages read.
    private static toTabularDatabaseInfo(model: ModelInfo): TabularDatabaseInfo {
        return {
            culture: model.culture,
            hasAutoDateTables: model.hasAutoDateTables,
            isReadOnly: model.isReadOnly,
            isForReportServer: model.isForReportServer,
            size: model.totalSize,
            columnsCount: model.columnCount,
            unreferencedCount: model.unreferencedColumnCount,
            tables: model.tables.map(table => ({
                name: table.name,
                rowsCount: table.rowCount,
                size: table.totalSize,
                isDateTable: table.isDateTable,
                isCreatedByManageDates: table.isCreatedByManageDates,
                isHidden: table.isHidden,
                hasColumns: (table.columns.length > 0),
                isQueryable: table.isQueryable
            })),
            columns: model.tables.flatMap(table => table.columns.map(column => ({
                name: daxName(table.name, column.name),
                columnName: column.name,
                tableName: table.name,
                columnCardinality: column.cardinality,
                size: column.totalSize,
                weight: column.weight,
                isHidden: column.isHidden,
                isReferenced: column.isReferenced,
                dataType: column.dataType
            })))
        };
    }

    // Replaces the obfuscated names with the real ones, which stay until the user closes the tab.
    deobfuscate(dictionaryFile: File) {
        return host.analyzeVpax(<File>this.sourceData, dictionaryFile)
            .then(model => this.loadModel(model));
    }

    analizeMeasure(measure: TabularMeasure): MeasureStatus  {

        let key = daxName(measure.tableName, measure.name);
        if (key in this.formattedMeasures) {
            let formattedMeasure = this.formattedMeasures[key];
            if (formattedMeasure.errors && formattedMeasure.errors.length) {
                return MeasureStatus.WithErrors;
            } else {
                if (measure.expression.localeCompare(formattedMeasure.expression) == 0) {
                    return MeasureStatus.Formatted;
                } else {
                    return MeasureStatus.NotFormatted;
                }
            }
        }
        return MeasureStatus.NotAnalyzed;
    }

    // Returns the preview of a measure if it was made with these options.
    getPreview(measure: TabularMeasure, options: PreviewOptions): FormattedMeasure | undefined {
        const preview = this.formattedMeasures[daxName(measure.tableName, measure.name)];

        return deepEqual(preview?.options, options) ? preview : undefined;
    }

    // Keeps new previews, which can arrive after the user has changed an option or formatted some of the measures. An
    // up-to-date preview gives way only if it has errors, which wrong separators can cause, and only to another one that's
    // up to date.
    addPreviews(previews: FormattedMeasure[], currentOptions: PreviewOptions) {
        for (const preview of previews) {
            const currentPreview = this.getPreview(preview, currentOptions);
            const isUpToDate = deepEqual(preview.options, currentOptions);
            if (!currentPreview || (currentPreview.errors.length > 0 && isUpToDate))
                this.formattedMeasures[daxName(preview.tableName, preview.name)] = preview;
        }
    }

    // Applies to the page what Bravo has written to the model, so that the user doesn't have to synchronize.
    updateMeasures(formattedMeasures: FormattedMeasure[]) {
        this.updateCount++;
        // A model can have thousands of measures, so look them up by name.
        const updates = new Map(formattedMeasures.map(measure => [daxName(measure.tableName, measure.name), measure]));
        for (const measure of this.measures) {
            const key = daxName(measure.tableName, measure.name);
            const formattedMeasure = updates.get(key);
            if (formattedMeasure) {
                measure.expression = formattedMeasure.expression;
                this.formattedMeasures[key] = formattedMeasure;
            }
        }
    }

    featureSupported(feature: string, pageType?: PageType): [boolean, string] {

        if (!this.loaded) return [false, null];

        let pageFeaturesPrefixes = {
            [PageType.AnalyzeModel]: "AnalyzeModel",
            [PageType.DaxFormatter]: "FormatDax",
            [PageType.ManageDates]: "ManageDates",
            [PageType.ExportData]: "ExportData",
            //[PageType.BestPractices]: "BestPractices",
        };
        let featurePrefix = (pageType ? pageFeaturesPrefixes[pageType] : "");

        // Check if feature is supported
        let expectedValue = (<any>TabularDatabaseFeature)[`${featurePrefix}${feature}`];
        let supported = ((this.features[0] & expectedValue) === expectedValue);

        // Get the unsupported reasons if any
        let reasons: Dic<string[]> = {
            common: []
        };
        Object.keys(TabularDatabaseFeatureUnsupportedReason).forEach(r => {
            let enumValue = Number(r);
            if (!isNaN(enumValue) && enumValue) { //Exclude None
                if ((this.features[1] & enumValue) === enumValue) {
                    let enumText = TabularDatabaseFeatureUnsupportedReason[enumValue];

                    let found = false;
                    let prefixes = Object.values(pageFeaturesPrefixes);
                    for (let i = 0; i < prefixes.length; i++) {
                        let prefix = prefixes[i];
                        if (enumText.startsWith(prefix)) {
                            if (!(prefix in reasons))
                                reasons[prefix] = [];
                            reasons[prefix].push(enumText);
                            found = true;
                            break;
                        }
                    }
                    if (!found)
                        reasons.common.push(enumText);
                }
            }
        });
        let group = (pageType && (featurePrefix in reasons) ? featurePrefix : "common");
        let reason = (reasons[group].length ? reasons[group][reasons[group].length - 1] : "");

        let reasonMessage = "";
        if (reason) {
            try { reasonMessage = i18n((<any>strings)[`sceneUnsupportedReason${reason}`]); }
            catch(ignore){}
        }

        return [supported, reasonMessage];
    }
}