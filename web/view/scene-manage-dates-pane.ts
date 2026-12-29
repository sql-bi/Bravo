/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { OptionsStore } from '../controllers/options';
import { OptionStruct, OptionValidation, Renderer } from '../helpers/renderer';
import { Utils, _ } from '../helpers/utils';
import { host } from '../main';
import { DateConfiguration, TableNameStatus, isSameTableName } from '../model/dates';
import { Doc } from '../model/doc';
import { AppError } from '../model/exceptions';
import { i18n } from '../model/i18n';
import { PBIDesktopReport } from '../model/pbi-report';
import { strings } from '../model/strings';
import { ManageDatesConfig, TableNameOption, TableNameOptions } from './scene-manage-dates';
import { TabularBrowser } from './tabular-browser';

export class ManageDatesScenePane {

    doc: Doc;
    dateConfigurations: DateConfiguration[];
    element: HTMLElement;
    config: OptionsStore<ManageDatesConfig>;
    itemBrowser: TabularBrowser; // The list of columns or measures, in the panes that have one

    constructor(config: OptionsStore<ManageDatesConfig>, doc: Doc, dateConfigurations: DateConfiguration[]) {
        this.config = config;
        this.doc = doc;
        this.dateConfigurations = dateConfigurations;
    }

    render(element: HTMLElement) {
        this.element = element;
    }

    update() {
        this.itemBrowser?.destroy();
        this.element.innerHTML = "";
        this.render(this.element);
    }

    destroy() {
        this.itemBrowser?.destroy();
        this.config = null;
        this.doc = null;
        this.dateConfigurations = null;
    }

    fieldReadonly(field: string) {
        let dateTablesReadonly = false;
        let holidaysTablesReadonly = false;
        this.dateConfigurations.forEach(dateConfiguration => {
            if (dateConfiguration.isCurrent) {
                dateTablesReadonly = true;

                if (dateConfiguration.holidaysAvailable && dateConfiguration.options.holidaysEnabled)
                    holidaysTablesReadonly = true;
            }
        });

        if (field == "dateTableName" || field == "dateReferenceTableName")
            return dateTablesReadonly;
        else if (field == "holidaysTableName" || field == "holidaysDefinitionTableName")
            return holidaysTablesReadonly;
        else
            return false;
    }

    // Checks the refused names of this pane again, because the user may have just changed the other field with the same name.
    recheckRefusedNames(optionsStruct: OptionStruct[]) {
        optionsStruct.filter(struct => struct.validation).forEach(struct => {
            const listener = <HTMLElement>_(`#${Utils.Text.slugify(struct.option)} .listener`, this.element);
            if (listener.closest(".validation-container").classList.contains("invalid"))
                Renderer.Options.validateOption(listener, struct);
        });
    }

    async validateField(field: TableNameOption): Promise<OptionValidation> {

        const name = this.config.options[field];

        const isSameName = (option: TableNameOption) => (option != field && isSameTableName(this.config.options[option], name));
        if (TableNameOptions.some(isSameName))
            return { valid: false, message: i18n(strings.tableValidationInvalid) };

        if (this.doc.orphan) return null;

        try {
            const { signal } = this.doc.createAbortController();
            const [status] = await host.checkDateTableNames(<PBIDesktopReport>this.doc.sourceData, [name], signal);
            // The user has typed another name in the meantime.
            if (this.config.options[field] != name) return this.validateField(field);

            const valid = (status == TableNameStatus.Available || status == TableNameStatus.Replaceable);
            return { 
                valid: valid,
                message: i18n(valid ? strings.tableValidationValid : strings.tableValidationInvalid) 
            };

        } catch (error) {
            // The status of the name is unknown. The model check asks again, and shows the reason if that fails too.
            return { valid: false, message: (<AppError>error).message };
        }
    }
}