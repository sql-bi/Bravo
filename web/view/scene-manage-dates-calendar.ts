/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { OptionStruct, OptionToggler, OptionType, Renderer } from '../helpers/renderer';
import { Dic, Utils, _ } from '../helpers/utils';
import { host, logger, optionsController, telemetry } from '../main';
import { DateConfiguration, DaysOfWeek, QuarterWeekType, TypeStartFiscalYear, WeeklyType, dateConfigurationName } from '../model/dates';
import { I18n, i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { ErrorAlert } from './error-alert';
import { OptionsDialog } from './options-dialog';
import { ManageDatesScenePane } from './scene-manage-dates-pane';
import { TemplatesState, showTemplatesNotice } from './templates-notice';

// The value of "(Browse...)", the last item in the list, which isn't a template.
const BROWSE_ITEM = -1;

export class ManageDatesSceneCalendar extends ManageDatesScenePane {

    templatesState: TemplatesState = { isComplete: true };

    render(element: HTMLElement) {
        super.render(element);

        const canBrowse = optionsController.getOption("customTemplatesEnabled");

        let optionsStruct: OptionStruct[] = [
            {
                option: "configurationIndex",
                icon: "calendar",
                name: i18n(strings.manageDatesCalendarTemplateName),
                description: `${i18n(strings.manageDatesCalendarTemplateNameDesc)} <span class="manage-templates link">${i18n(strings.manageDatesManageTemplates)}</span>`,
                bold: true,
                type: OptionType.select,
                valueType: "number",
                values: [
                    ...this.dateConfigurations.map((_dateConfiguration, index) => [String(index), ""]),
                    ...(canBrowse ? [[String(BROWSE_ITEM), `(${i18n(strings.devTemplatesBrowse)}...)`]] : [])
                ],
                // The list goes back to the previous item, and browseTemplate selects the new one.
                onBeforeChange: async (e, value: number) => {
                    if (value != BROWSE_ITEM) return true;
                    this.browseTemplate();
                    return false;
                },
                onChange: (e, value: number) => {
                    this.changeDateConfiguration(this.dateConfigurations[value]);
                }
            }
        ];
        //optionsStruct.push(this.conditionalOption("monthsInYear"));
        optionsStruct.push(this.conditionalOption("quarterWeekType"));
        optionsStruct.push(this.conditionalOption("firstFiscalMonth"));
        optionsStruct.push(this.conditionalOption("firstDayOfWeek"));
        optionsStruct.push(this.conditionalOption("typeStartFiscalYear"));
        optionsStruct.push(this.conditionalOption("weeklyType"));

        let html = `
            <div class="menu-body-desc">${i18n(strings.manageDatesCalendarDesc)}</div>
            <div class="options"></div>
            <div class="templates-notice option-notice" hidden></div>
        `;
        element.insertAdjacentHTML("beforeend", html);

        optionsStruct.forEach(struct => {
            Renderer.Options.render(struct, _(".options", element), this.config);
        });

        // The name of a template can come from the report, so add it as text.
        const selectElement = <HTMLSelectElement>_("#configurationindex .listener", element);
        this.dateConfigurations.forEach((dateConfiguration, index) => {
            selectElement.options[index].text = dateConfigurationName(dateConfiguration);
        });

        _(".manage-templates", element).addEventListener("click", e => {
            e.preventDefault();
            new OptionsDialog().show("dev");
        });

        showTemplatesNotice(_(".templates-notice", element), this.templatesState);
    }

    // Lets the user choose a template that isn't in the list, for this page only.
    async browseTemplate() {
        try {
            const pickedConfiguration = await host.pickDateTemplate();
            // The tab was closed in the meantime.
            if (!pickedConfiguration || !this.config) return;

            telemetry.track("Manage Dates: Load Custom Template");

            let index = this.dateConfigurations.findIndex(({ templateId }) => templateId == pickedConfiguration.templateId);
            if (index == -1)
                index = this.dateConfigurations.push(pickedConfiguration) - 1;

            this.config.options.configurationIndex = index;
            this.config.options.defaults = this.dateConfigurations[index].options.defaults;
            this.update();
            this.config.trigger("availability.change");
            this.config.trigger("change");

        } catch (error) {
            const alert = new ErrorAlert(error, i18n(strings.error));
            alert.show();
            try { logger.logError(error); } catch(ignore) {}
        }
    }

    // Takes over only what belongs to the template. The other options, such as the names of the tables, stay the same.
    changeDateConfiguration(dateConfiguration: DateConfiguration) {

        // What the user changes stays in the template, so it's still there when the user comes back to the template.
        const defaults = <Dic<any>>dateConfiguration.options.defaults;
        this.config.options.defaults = defaults;

        for (let option in defaults) {
            let optionName = `defaults.${option}`;
            let optionValue = defaults[option];

            //TODO This works only with strings|numbers - for booleans specific conditions are needed
            (<HTMLInputElement|HTMLSelectElement>_(`#${Utils.Text.slugify(optionName)} .listener`, this.element)).value = optionValue;   
        }

        this.config.trigger("availability.change");
    }
   
    conditionalOption(option: string): OptionStruct {
        
        let parentOption = "configurationIndex";
        let optionName = `defaults.${option}`;
        let toggledBy: OptionToggler = {
            option: parentOption,
            value: []
        };
        this.dateConfigurations
            .forEach((dateConfiguration, index) => {
                if (option in dateConfiguration.options.defaults)
                    (<string[]>toggledBy.value).push(String(index));
            });

        switch (option) {
            case "firstFiscalMonth":
                let monthFormatter = new Intl.DateTimeFormat(I18n.instance.locale.locale, { month: "long" });
                let monthValues: string[][] = [];
                for (let i = 0; i < 12; i++)
                    monthValues.push([(i + 1).toString(), monthFormatter.format(new Date(1970, i, 1))]);

                return {
                    name: i18n(strings.manageDatesTemplateFirstFiscalMonth),
                    parent: parentOption,
                    description: i18n(strings.manageDatesTemplateFirstFiscalMonthDesc),
                    option: optionName,
                    type: OptionType.select,
                    valueType: "number",
                    values: monthValues,
                    toggledBy: toggledBy
                };

            case "firstDayOfWeek":
                let weekFormatter = new Intl.DateTimeFormat(I18n.instance.locale.locale, { weekday: "long" });
                let weekValues: string[][] = [];
                
                DaysOfWeek.forEach((day, index) => {
                    // January 4, 1970 was a Sunday.
                    weekValues.push([day, weekFormatter.format(new Date(1970, 0, index + 4))]);
                });

                return {
                    name: i18n(strings.manageDatesTemplateFirstDayOfWeek),
                    parent: parentOption,
                    description: i18n(strings.manageDatesTemplateFirstDayOfWeekDesc),
                    option: optionName,
                    type: OptionType.select,
                    values: weekValues,
                    toggledBy: toggledBy
                };

            /*case "monthsInYear":
                return {
                    name: i18n(strings.manageDatesTemplateMonthsInYear),
                    parent: parentOption,
                    description: i18n(strings.manageDatesTemplateMonthsInYearDesc),
                    option: optionName,
                    type: OptionType.number,
                    range: [12, 13],
                    toggledBy: toggledBy
                }; */

            case "quarterWeekType":
                return {
                    name: i18n(strings.manageDatesTemplateQuarterWeekType),
                    parent: parentOption,
                    description: i18n(strings.manageDatesTemplateQuarterWeekTypeDesc),
                    option: optionName,
                    type: OptionType.select,
                    values: [
                        [QuarterWeekType.Weekly445, "4-4-5"],
                        [QuarterWeekType.Weekly454, "4-5-4"],
                        [QuarterWeekType.Weekly544, "5-4-4"],
                    ],
                    toggledBy: toggledBy
                };

            case "weeklyType":
                return {
                    name: i18n(strings.manageDatesTemplateWeeklyType),
                    parent: parentOption,
                    description: i18n(strings.manageDatesTemplateWeeklyTypeDesc),
                    option: optionName,
                    type: OptionType.select,
                    values: [
                        [WeeklyType.Last, i18n(strings.manageDatesTemplateWeeklyTypeLast)],
                        [WeeklyType.Nearest, i18n(strings.manageDatesTemplateWeeklyTypeNearest)],
                    ],
                    toggledBy: toggledBy
                };

            case "typeStartFiscalYear":
                return {
                    name: i18n(strings.manageDatesTemplateTypeStartFiscalYear),
                    parent: parentOption,
                    description: i18n(strings.manageDatesTemplateTypeStartFiscalYearDesc),
                    option: optionName,
                    type: OptionType.select,
                    values: [
                        [TypeStartFiscalYear.FirstDayOfFiscalYear, i18n(strings.manageDatesTemplateTypeStartFiscalYearFirst)],
                        [TypeStartFiscalYear.LastDayOfFiscalYear, i18n(strings.manageDatesTemplateTypeStartFiscalYearLast)],
                    ],
                    toggledBy: toggledBy
                };
        }

        return null;
    }

}