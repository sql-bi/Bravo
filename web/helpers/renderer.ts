/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { OptionsStore } from '../controllers/options';
import { Utils, _, __ } from '../helpers/utils';
import { i18n, i18nText } from '../model/i18n';
import { Html, html } from './html';
import { strings } from '../model/strings';
import { ContextMenu } from './contextmenu';

export interface OptionStruct {
    id?: string
    option?: string
    icon?: string
    bold?: boolean
    placeholder?: string | Html
    readonly?: boolean
    lockedByPolicy?: boolean
    parent?: string
    name?: string | Html
    description?: string | Html
    additionalNotes?: string | Html
    attributes?: Html
    cssClass?: string
    type: OptionType
    valueType?: "string"|"number"|"boolean"
    values?: (string | number | Html)[][]
    range?: number[]
    value?: any
    toggledBy?: OptionToggler
    validTooltip?: string
    invalidTooltip?: string
    silentUpdate?: boolean
    reverse?: boolean
    customHtml?: () => Html
    validation?: (name: string, value: string, initial: boolean) => Promise<OptionValidation>
    onBeforeChange?: (e: Event, value: any) => Promise<boolean>
    onChange?: (e: Event, value: any) => void
    onClick?: (e: Event) => void
    onKeydown?: (e: Event, value: string) => void
}
export interface OptionToggler {
    option: string
    value: (string | number)[] | string | boolean | number
}

export interface OptionValidation {
    valid: boolean
    message: string
}

export enum OptionType {
    button,
    buttonAlt,
    select,
    switch,
    text,
    textarea,
    number,
    description,
    customCtrl,
    custom
}

export module Renderer {

    export module Text {

        export function renderExpandable(text: string, maxLength: number, thresholdLength?: number, more?: string | Html, less?: string | Html) {
            if (!thresholdLength) thresholdLength = maxLength;
            if (!more) more = i18n(strings.more);
            if (!less) less = i18n(strings.less);
            if (text.length >= thresholdLength) {
                let blocks = Utils.Text.splinter(text, maxLength);
                return html`
                    <span class="expandable">
                        ${blocks[0]} <span class="expandable-content">${blocks[1]}</span> 
                        <span class="expander" data-more="${more}" data-less="${less}">${more}</span>
                    </span>
                `;
            } else {
                return html`${text}`;
            }
        }
    }
    
    export module Options {

        export function render(struct: OptionStruct, element: HTMLElement, store: OptionsStore<any>) {

            let id = Utils.Text.slugify(struct.id ? struct.id : (struct.option ? struct.option : struct.name.toString())); //Utils.DOM.uniqueId()
            let value = (Utils.Obj.isSet(struct.value) ? struct.value : (struct.option ? store.getOption(struct.option) : ""));
            let valid = (struct.option ? store.isValid(struct.option) : true);
            let valueType = (struct.valueType ? struct.valueType : 
                (struct.type == OptionType.switch ? "boolean" : (
                 struct.type == OptionType.number ? "number": 
                 "string")));

            let ctrlHtml = html``;
            switch (struct.type) {
                case OptionType.button: 
                case OptionType.buttonAlt: 
                    ctrlHtml = html`
                        <div class="listener button${ struct.type == OptionType.buttonAlt ? " button-alt" : ""}" ${struct.readonly || struct.lockedByPolicy ? "disabled" : ""} ${struct.attributes ? struct.attributes : ""}>${value}</div>
                    `;
                    break;

                case OptionType.description:
                    ctrlHtml = html`
                        <div class="notice" ${struct.attributes ? struct.attributes : ""}>${struct.description}</div>
                    `;
                    break;

                case OptionType.select:

                    ctrlHtml = html`
                        <select class="listener" ${struct.readonly || struct.lockedByPolicy ? "disabled" : ""} ${struct.attributes ? struct.attributes : ""}>
                            ${struct.values.map(_value => html`
                                <option value="${_value[0]}" ${value == _value[0] ? "selected" : ""}>${_value[1]}</option>
                            `)}
                        </select>
                    `;
                    break;

                case OptionType.switch:
                    ctrlHtml = html`
                        <div class="switch-container">
                            <label class="switch"><input type="checkbox" class="listener" ${(value && !struct.reverse) || (!value && struct.reverse) ? "checked" : ""} ${struct.readonly || struct.lockedByPolicy ? "disabled" : ""} ${struct.attributes ? struct.attributes : ""}><span class="slider"></span></label> 
                        </div>
                    `;
                    break;

                case OptionType.text:
                    ctrlHtml = html`
                        <div class="validation-container${!valid ? " invalid" : ""}">
                            <div class="validation-input">
                                <input type="text" class="listener" value="${value}" ${struct.attributes ? struct.attributes : ""} ${struct.readonly || struct.lockedByPolicy ? "disabled" : ""} ${struct.placeholder ? html` placeholder="${struct.placeholder}"` : ""}>
                                <div class="status icon"></div>
                            </div>
                            <div class="validation-desc">${!valid ? i18n(strings.optionInvalidValue) : ""}</div>
                        </div>
                    `;
                    break;

                case OptionType.textarea:
                    ctrlHtml = html`
                        <div class="validation-container contains-textarea${!valid ? " invalid" : ""}">
                            <div class="validation-input">
                                <textarea rows="3" class="listener" ${struct.attributes ? struct.attributes : ""} ${struct.readonly || struct.lockedByPolicy ? "disabled" : ""} ${struct.placeholder ? html` placeholder="${struct.placeholder}"` : ""}>${value}</textarea>
                                <div class="status icon"></div>
                            </div>
                            <div class="validation-desc">${!valid ? i18n(strings.optionInvalidValue) : ""}</div>
                        </div>
                    `;
                    break;

                case OptionType.number:
                    ctrlHtml = html`
                        <input type="number" ${struct.range && struct.range.length ? html`min="${struct.range[0]}"` : ""} ${struct.readonly || struct.lockedByPolicy ? "disabled" : ""} ${struct.range && struct.range.length > 1 ? html`max="${struct.range[1]}"` : ""} class="listener" value="${value}" ${struct.attributes ? struct.attributes : ""} ${struct.placeholder ? html` placeholder="${struct.placeholder}"` : ""}>
                    `;
                    break;

                case OptionType.customCtrl:
                    if (Utils.Obj.isSet(struct.customHtml))
                        ctrlHtml = struct.customHtml();
                    break;
                    
                default:

            }

            let isHidden = false;
            let toggledByClass = "";
            if (struct.toggledBy) {
                let toggler = <HTMLElement>_(`#${Utils.Text.slugify(struct.toggledBy.option)}`, element);
                if (toggler) {

                    if (toggler.hasAttribute("hidden")) 
                        isHidden = true;

                    let listener = _(".listener", toggler);
                    if (!listener.empty) {

                        // TODO: This doesn't work with input text
                        let togglerValue = (listener.nodeName == "SELECT" ? 
                            (<HTMLSelectElement>listener).value : 
                            (<HTMLInputElement>listener).checked.toString()
                        );

                        isHidden = true;
                        toggledByClass = ` toggled-by-${Utils.Text.slugify(struct.toggledBy.option)}`;
                        let _values = <string[]>(Utils.Obj.isArray(struct.toggledBy.value) ?
                            struct.toggledBy.value :
                            [struct.toggledBy.value.toString()]
                        );
                        _values.forEach(_value => {
                            toggledByClass += ` toggle-if-${Utils.Text.slugify(_value.toString())}`;
                            if (togglerValue == _value) isHidden = false;
                        });
                    }
                }
            }

            const option = html`
                <div id="${id}" class="option ${struct.parent ? "child": ""} ${toggledByClass} ${struct.cssClass ? struct.cssClass : ""}" ${isHidden ? "hidden" : ""}> 
                    ${struct.type == OptionType.custom ? 
                        (
                            Utils.Obj.isSet(struct.customHtml) ? struct.customHtml() : ""
                        ) : 
                        html` 
                            ${struct.icon ? html`<div class="option-icon icon icon-${struct.icon}"></div>` : (struct.parent ? html`<div class="option-icon icon"></div>` : "")}
                            <div class="title">
                                <div class="name ${struct.bold ? "bold" : ""}">${struct.name}</div>
                                ${struct.description && struct.type != OptionType.description ? 
                                    html`<div class="desc">${struct.description /*Renderer.Text.renderExpandable(struct.description, 150, 170)*/}</div>` :
                                    ""
                                }
                                ${struct.lockedByPolicy ? html`
                                    <div class="policy-notice">
                                        ${i18n(strings.optionPolicyNotice)}
                                    </div>
                                ` : ""}
                                ${struct.type == OptionType.textarea ? ctrlHtml : ""}
                            </div>
                            ${struct.type == OptionType.textarea ? "": html`
                                <div class="action">
                                    ${ctrlHtml}
                                </div>
                            `}
                        `
                    }
                    
                </div>
            `;

            if (struct.parent) {
                let container = _(`#${Utils.Text.slugify(struct.parent)}`, element);
                if (!container.empty) 
                    container
                        .closest(".option-container")
                        .append(option.toFragment());
            } else {
                element.append(html`
                    <div class="option-container">${option}</div>
                    ${struct.additionalNotes ? html`
                        <div class="option-notice">${struct.additionalNotes}</div>
                    ` : ""}
                `.toFragment());
            }

            const toggleOptionContainer = () => {
                __(".option-container", element).forEach((div: HTMLElement) => {
                    div.toggle(__(".option:not([hidden])", div).length > 0);
                });
            };
            toggleOptionContainer();

            const listener = _(`#${id} .listener`, element);
            
            if (!struct.readonly && ! struct.lockedByPolicy) {
                Options.validateOption(listener, struct, true);

                if (struct.type == OptionType.switch || 
                    struct.type == OptionType.select || 
                    struct.type == OptionType.text || 
                    struct.type == OptionType.textarea || 
                    struct.type == OptionType.number
                ) {
                    listener.dataset["prev"] = (<HTMLSelectElement|HTMLInputElement>listener).value;
                    listener.addEventListener("change", e => {
                        
                        let el = <HTMLInputElement|HTMLSelectElement>e.target; 

                        const getValue = () => {
                            let convertedValue: any = (struct.type == OptionType.switch ? (<HTMLInputElement>el).checked : el.value.trim());
                            if (typeof convertedValue === "string") {
                                if (valueType == "number") convertedValue = Number(convertedValue);
                                if (valueType == "boolean") convertedValue = (convertedValue == "true");
                            }
                            return convertedValue;
                        };

                        const applyValue = () => {
                            let newValue = getValue();
                            if (struct.option)
                                store.update(struct.option, (struct.type == OptionType.switch && struct.reverse ? !newValue : newValue), (struct.silentUpdate ? false : true))
                                    .then(ok => {
                                        renderCtrlStatus(el, { valid: ok, message: ok ? "": i18nText(strings.optionInvalidValue) });
                                    });
                            
                            __(`.toggled-by-${id}`, element).forEach((div: HTMLElement) => {
                                div.toggle(div.classList.contains(`toggle-if-${Utils.Text.slugify(newValue.toString())}`));
                            });

                            toggleOptionContainer();

                            Options.validateOption(el, struct); //Validate callback

                            if (Utils.Obj.isSet(struct.onChange))
                                struct.onChange(e, newValue);

                            el.dataset["prev"] = newValue;
                        };

                        const revertValue = ()=>{
                            if (struct.type == OptionType.switch) {
                                (<HTMLInputElement>el).checked = (el.dataset["prev"] == "true");
                            } else {
                                el.value = el.dataset["prev"];
                            }
                        };

                        if (Utils.Obj.isSet(struct.onBeforeChange))
                            struct.onBeforeChange(e, getValue())
                                .then(changed => {
                                    if (changed)
                                        applyValue();
                                    else
                                        revertValue();
                                });
                        else
                            applyValue();
                    });
                }

                if (struct.type == OptionType.text || struct.type == OptionType.number || struct.type == OptionType.textarea) {

                    if (Utils.Obj.isSet(struct.onKeydown)) {
                        listener.addEventListener("keydown", e => {
                            
                            let el = <HTMLInputElement>e.currentTarget; 
                            let newValue = el.value + e.key;
                            struct.onKeydown(e, newValue);
                        });
                    }

                    listener.addEventListener("contextmenu", e => {
                        e.preventDefault();
            
                        let el = <HTMLInputElement>e.currentTarget;
                        if (el.hasAttribute("disabled")) return;
            
                        let selection = el.value.substring(el.selectionStart, el.selectionEnd);
                        ContextMenu.editorContextMenu(e, selection, el.value, el);
                    });
                }

                if ((struct.type == OptionType.button || struct.type == OptionType.buttonAlt )&& Utils.Obj.isSet(struct.onClick)) {
                    listener.addEventListener("click", e => {
                        struct.onClick(e);
                    });
                }
            }
        }

        export function validateOption(element: HTMLElement, struct: OptionStruct, initial = false) {
            if ((struct.type == OptionType.text || struct.type == OptionType.textarea) && !struct.readonly && !struct.lockedByPolicy && Utils.Obj.isSet(struct.validation)) {
                let validationContainer = element.closest(".validation-container");
                validationContainer.classList.remove("valid", "invalid");
                validationContainer.classList.add("validating");
                
                let validationDesc = _(".validation-desc", validationContainer);
                validationDesc.innerText = i18nText(strings.validating);

                struct.validation((struct.option ? struct.option : struct.name.toString()), (<HTMLInputElement>element).value, initial)
                    .then(response => renderCtrlStatus(element, response));
            }
        }

        function renderCtrlStatus(element: HTMLElement, response: OptionValidation) {
            const validationContainer = element.closest(".validation-container");
            if (!validationContainer) return;

            validationContainer.classList.remove("validating");

            const validationDesc = _(".validation-desc", validationContainer);
            if (response && !response.valid) {
                validationContainer.classList.add("invalid");
                validationDesc.innerText = response.message;
            } else {
                validationContainer.classList.remove("invalid");
                validationDesc.innerText = "";
            }
        }
    }
}