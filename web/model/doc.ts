/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { host } from "../main";
import { FormatOptions, ModelInfo, ModelSource } from '../controllers/host';
import { Dic, Utils } from '../helpers/utils';
import { daxName, FormattedMeasure, TabularDatabase, TabularDatabaseFeature, TabularDatabaseFeatureUnsupportedReason, TabularDatabaseInfo, TabularMeasure } from './tabular';
import { deepEqual } from 'fast-equals';
import { PBICloudDataset } from './pbi-dataset';
import { PBIDesktopReport } from './pbi-report';
import { AppError } from '../model/exceptions';
import * as sanitizeHtml from 'sanitize-html';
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
    name: string;
    type: DocType;
    sourceData: File | PBICloudDataset | PBIDesktopReport;
    model: TabularDatabaseInfo;
    source: ModelSource;
    measures: TabularMeasure[];
    features: [TabularDatabaseFeature, TabularDatabaseFeatureUnsupportedReason];
    formattedMeasures: Dic<FormattedMeasure>;
    isObfuscated = false;
    lastSync: number;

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

    constructor(name: string, type: DocType, sourceData: File | PBICloudDataset | PBIDesktopReport) {
        this.name = (name ? sanitizeHtml(name, { allowedTags: [], allowedAttributes: {} }) : i18n(strings.defaultTabName));
        this.type = type;
        this.sourceData = sourceData;
        this.id = Doc.getId(type, sourceData);
        
        this.orphan = false;
    }

    static getId(type: DocType, sourceData: File | PBICloudDataset | PBIDesktopReport): string {
        if (sourceData) {
            switch (type) {
                case DocType.vpax:

                    let file = (<File>sourceData);
                    let hash = Md5.hashStr(file.name + file.lastModified + file.size);
                    return `${type}_${hash}`;

                case DocType.dataset:
                    let dataset = (<PBICloudDataset>sourceData);
                    return `${type}_${dataset.serverName}_${dataset.databaseName}`;
                    //return `${type}_${dataset.databaseName}`;

                case DocType.pbix:
                    return `${type}_${(<PBIDesktopReport>sourceData).id}`;
            }
        }
        return Utils.Text.uuid();
    }

    sync() {

        const processResponse = (response: TabularDatabase)  => {

            if (response && response.model) {

                this.model = response.model;
                this.setMeasures(response.measures);
                this.features = [response.features, response.featureUnsupportedReasons];
                this.loaded = true;
                this.lastSync = Date.now();


                Promise.resolve();

            } else {
                Promise.reject();
            }
        };

        if (this.sourceData) {
            if (this.type == DocType.vpax) {
                return host.analyzeVpax(<File>this.sourceData)
                    .then(model => this.loadModel(model));

            } else if (this.type == DocType.dataset) {
                return host.getModelFromDataset(<PBICloudDataset>this.sourceData)
                    .then(response => {

                        // Update the source dataset as it may have changed
                        this.sourceData = response[1]; 
                        this.rename(this.sourceData.name);

                        return processResponse(response[0]);
                    });

            } else if (this.type == DocType.pbix) {

                return host.analyzeReport(<PBIDesktopReport>this.sourceData)
                    .then(model => this.loadModel(model));
            }
        }

        return new Promise((resolve, reject) => { 
            reject(AppError.InitFromResponseStatus(Utils.ResponseStatusCode.InternalError)); 
        });
    }

    // Takes over the current name of the report, which changes after a "Save as". Returns whether it's a new one.
    rename(name: string): boolean {
        const oldName = this.name;
        this.name = sanitizeHtml(name, { allowedTags: [], allowedAttributes: {} });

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

    // Removes the previews only if a measure has changed: other changes, such as a data refresh, leave them valid. If
    // nothing has changed, the array stays the same too, and that's how a page can tell.
    private setMeasures(measures: TabularMeasure[]) {
        if (deepEqual(measures, this.measures)) return;

        this.measures = measures;
        this.formattedMeasures = {};
    }

    // What the pages can do with a report or with a VPAX file, and why they can't do the rest.
    private getFeatures(): [TabularDatabaseFeature, TabularDatabaseFeatureUnsupportedReason] {
        if (this.type == DocType.pbix) {
            // Bravo can't write to a model yet, so Format DAX looks as it does for a model that nobody can change.
            const features = TabularDatabaseFeature.AnalyzeModelAll
                | TabularDatabaseFeature.FormatDaxPage
                | TabularDatabaseFeature.FormatDaxSynchronize;

            return [features, TabularDatabaseFeatureUnsupportedReason.None];
        }

        let features = TabularDatabaseFeature.AnalyzeModelPage | TabularDatabaseFeature.FormatDaxPage;
        if (this.isObfuscated)
            features |= TabularDatabaseFeature.AnalyzeModelDeobfuscateVpax | TabularDatabaseFeature.FormatDaxDeobfuscateVpax;

        return [features, TabularDatabaseFeatureUnsupportedReason.MetadataOnly];
    }

    // Turns what the API returns into the model that the pages read.
    private static toTabularDatabaseInfo(model: ModelInfo): TabularDatabaseInfo {
        return {
            size: model.totalSize,
            columnsCount: model.columnCount,
            unreferencedCount: model.unreferencedColumnCount,
            tables: model.tables.map(table => ({
                name: table.name,
                rowsCount: table.rowCount
            })),
            columns: model.tables.flatMap(table => table.columns.map(column => ({
                name: daxName(table.name, column.name),
                columnName: column.name,
                tableName: table.name,
                columnCardinality: column.cardinality,
                size: column.totalSize,
                weight: column.weight,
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

    // Whether a measure has a preview made with these options.
    hasPreview(measure: TabularMeasure, options: FormatOptions): boolean {
        const key = daxName(measure.tableName, measure.name);

        return deepEqual(this.formattedMeasures[key]?.options, options);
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