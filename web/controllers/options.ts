/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dispatchable } from '../helpers/dispatchable';
import { Dic, Utils } from '../helpers/utils';
import { applicationInfo, host } from '../main';
import { DateTemplate } from '../model/dates';
import { AppError, settingsReadFailedProblem } from '../model/exceptions';
import { I18n } from '../model/i18n';
import { DaxLineBreakStyle } from '../model/tabular';
import { MultiViewPaneMode } from '../view/multiview-pane';
import { SettingsResponse } from './host';
import { ThemeType } from './theme';

export interface Options {
    theme: ThemeType
    telemetryEnabled: boolean
    customTemplatesEnabled: boolean
    updateCheckEnabled: boolean
    useSystemBrowserForAuthentication: boolean
    diagnosticLevel: DiagnosticLevelType
    proxy: ProxyOptions
    customOptions?: ClientOptions
} 

export interface Policies {
    telemetryEnabled?: boolean | null
    updateCheckEnabled?: boolean | null
    useSystemBrowserForAuthentication?: boolean | null
    builtInTemplatesEnabled?: boolean | null
    customTemplatesEnabled?: boolean | null
    customTemplatesOrganizationRepositoryPath?: string | null
}

export interface ProxyOptions {
    type: ProxyType
    useDefaultCredentials: boolean
    address: string
    bypassOnLocal: boolean
    bypassList: string
}

export enum ProxyType {
    None = "none",
    System = "system",
    Custom = "custom"
}

export interface ClientOptions {
    sidebarCollapsed: boolean
    locale: string
    formatting: ClientOptionsFormatting
    editor: ClientOptionsEditor
    sizes: Dic<number[]>
    templates: DateTemplate[]
    alerts: Dic<boolean>
}

export interface ClientOptionsFormatting {
    preview: boolean
    previewLayout: MultiViewPaneMode
    region: ClientOptionsFormattingRegion
    daxFormatter: FormatDaxOptions
}

export interface ClientOptionsEditor {
    zoom: number
    wrapping: boolean
    whitespaces: boolean
}

export enum ClientOptionsFormattingRegion {
    Auto = "Auto",
    US = "US",
    EU = "EU"
}

export interface FormatDaxOptions {
    lineStyle: DaxFormatterLineStyle
    lineBreakStyle: DaxLineBreakStyle
    autoLineBreakStyle: DaxLineBreakStyle
    spacingStyle: DaxFormatterSpacingStyle
    listSeparator?: string
    decimalSeparator?: string
    includeTimeIntelligence?: boolean
}

export enum DaxFormatterLineStyle {
    LongLine = 0,
    ShortLine = 1
}

export enum DaxFormatterSpacingStyle {
    SpaceAfterFunction = 0, 
    NoSpaceAfterFunction = 1
}

export enum DiagnosticLevelType {
    None = "none",
    Basic = "basic",
    Verbose = "verbose",
}

export class OptionsStore<T> extends Dispatchable {

    options: T;
    invalidOptions: Dic<boolean> = {};

    constructor(options?: T) {
        super();
        this.options = options;
    }

    getOption(optionPath: string): any {

        let obj = this.options; 
        let path = optionPath.split(".");
        for (let i = 0; i < path.length; i++) {
            let prop = path[i];
            if (i == path.length - 1) {
                return (<any>obj)[prop];
            } else { 
                if (/*!(prop in obj)*/!obj.hasOwnProperty(prop))
                    break;
                obj = (<any>obj)[prop];
            }
        }
        return null;
    }

    isValid(optionPath: string) {
        return (!this.invalidOptions[optionPath]);
    }

    update(optionPath: string, value: any, triggerChange = false) {

        let changed = {};
        let changedOptions = changed;

        let triggerPath = "";

        let obj = this.options; 
        let path = optionPath.split(".");

        path.forEach((prop, index) => {
            if (index == path.length - 1) {
                (<any>obj)[prop] = value;
                (<any>changed)[prop] = value;
            } else { 
                if (/*!(prop in obj)*/!obj.hasOwnProperty(prop))
                    (<any>obj)[prop] = {};
                obj = (<any>obj)[prop];
                
                (<any>changed)[prop] = {};
                changed = (<any>changed)[prop];
            }
            triggerPath += `${prop}.`;
        });

        return this.save()
            .then(ok => {
                if (ok) 
                    delete this.invalidOptions[optionPath];
                else
                    this.invalidOptions[optionPath] = true;
                return ok;
            })
            .finally(() => {
                if (triggerChange) {
                    this.trigger("change", changedOptions);
                    this.trigger(`${triggerPath}change`, changedOptions);
                }
            });
    }

    save() {
        this.trigger("save");
        return Promise.resolve(true);
    }
}
export class OptionsController extends OptionsStore<Options> {

    canSave: boolean;
    policies: Policies;
    lastSave = Promise.resolve();
    lastSaveFailed = false;

    // Only for what the host leaves out: it sends every setting that has a value.
    defaultOptions = {
        proxy: {
            address: "",
            bypassList: ""
        },
        customOptions: <ClientOptions>{
            sidebarCollapsed: false,
            locale: applicationInfo.culture,
            formatting: {
                preview: false,
                previewLayout: MultiViewPaneMode.Tabs,
                region: ClientOptionsFormattingRegion.Auto,
                daxFormatter: {
                    spacingStyle: DaxFormatterSpacingStyle.SpaceAfterFunction,
                    lineStyle: DaxFormatterLineStyle.LongLine,
                    lineBreakStyle: DaxLineBreakStyle.InitialLineBreak,
                    autoLineBreakStyle: DaxLineBreakStyle.InitialLineBreak,
                    includeTimeIntelligence: false
                }
            },
            editor: {
                zoom: 1,
                wrapping: true,
                whitespaces: false
            },
            sizes: {
                main: [70, 30],
                formatDax: [50, 50],
                manageDates: [75, 25],
                manageDatesPreview: [20, 80]
            },
            templates: [],
            alerts: {}
        }
    };

    constructor({ settings, policies, problem }: SettingsResponse) {
        super(settings);

        // Keep the policies out of the options: saving writes every option to the user's settings file.
        this.policies = policies;
        this.options = Utils.Obj.merge<any>(this.defaultOptions, settings);

        // If the settings file couldn't be opened, its content may be valid. Don't overwrite it with defaults.
        this.canSave = (problem?.type !== settingsReadFailedProblem);

        // Bravo 1.x saves the Windows culture, such as "it-IT", if the user never chooses a language.
        const customOptions = this.options.customOptions;
        customOptions.locale = I18n.GetLanguage(customOptions.locale);
    }

    /**
     * Save all the options. Always resolves to true, because a failed save doesn't make an option invalid. The
     * "saveError" event reports the first failure, and then nothing until a save succeeds.
     */
    save() {
        if (!this.canSave) return Promise.resolve(true);

        // Run one save at a time, so that the latest options win.
        this.lastSave = this.lastSave
            .then(() => host.saveSettings(this.options))
            .then(() => {
                this.lastSaveFailed = false;
            })
            .catch((error: AppError) => {
                if (!this.lastSaveFailed)
                    this.trigger("saveError", error);
                this.lastSaveFailed = true;
            });

        return this.lastSave.then(() => true);
    }

    /**
     * Get the effective policy value for the passed option path, or `undefined`/`null` if not configured.
     * A policy applies at group level only when the value found along the path is itself a scalar
     * (not a plain object) - in that case every option under that group inherits it. If the value found
     * is a plain object, it is a dictionary of per-child overrides: an exact-leaf match is required,
     * siblings that aren't explicitly configured are NOT locked by the rest of the group.
     * E.g. (with policies = { telemetryEnabled: false, customOptions: { formatting: { preview: true } }, proxy: true }):
     *  - telemetryEnabled              -> false (scalar leaf match)
     *  - customOptions.formatting.preview -> true (scalar leaf match)
     *  - customOptions.formatting.region  -> undefined (sibling not configured - NOT locked)
     *  - proxy.address                 -> true (proxy itself is a scalar - cascades to every child)
     */
    optionPolicy(optionPath: string): any {
        let obj: any = this.policies;

        // Invariant: obj is a plain object at the start of every iteration (the loop returns
        // as soon as it isn't), so there is no need to guard against a non-object obj here.
        for (const prop of optionPath.split(".")) {
            obj = obj[prop];

            if (obj === null || obj === undefined || typeof obj !== "object")
                return obj; // leaf value, or a scalar found mid-path (group-level cascade)
        }

        return undefined; // path resolved to a plain object, not a usable scalar policy value
    }

    optionIsPolicyLocked(optionPath: string) {
        return (this.optionPolicy(optionPath) != null);
    }

    /**
     * Get the effective value for the passed option path: the policy value when one is
     * configured (matching `optionIsPolicyLocked`), otherwise the user-configured option value.
     * Overridden so every consumer of `getOption` - including the generic dialog renderer -
     * automatically reflects policy overrides instead of the raw (possibly locked-but-stale) setting.
     */
    getOption(optionPath: string): any {
        const policyValue = this.optionPolicy(optionPath);
        return (policyValue != null ? policyValue : super.getOption(optionPath));
    }
}