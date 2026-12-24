/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dic, Utils, __ } from '../helpers/utils';
import { Doc, DocType } from '../model/doc';
import { Scene } from '../view/scene';
import { ErrorScene } from '../view/scene-error';
import { LoaderScene } from '../view/scene-loader';
import { View } from '../view/view';
import { AppError, AppErrorType } from '../model/exceptions';
import { Page, PageType } from './page';
import { host, logger, pbiDesktop, telemetry } from '../main';
import { PBIDesktopReport } from '../model/pbi-report';
import { ErrorAlert } from '../view/error-alert';

export class Sheet extends View { 
    
    blockingScene: Scene;
    pages: Dic<Page> = {};
    currentPage: Page;
    doc: Doc;
    syncing: boolean;
    loading: boolean;

    constructor(id: string, container: HTMLElement, doc: Doc) {
        super(id, container);
        this.element.classList.add("sheet");

        this.doc = doc;
        this.syncing = false;
        this.loading = false;

        for (let type in PageType) {
            this.pages[type] = new Page(`${id}_${type}`, this.element, <PageType>type, doc);
        }

        this.listen();
    }

    destroy() {
        this.pages = null;
    
        if (this.doc.type == DocType.pbix) {
            pbiDesktop.off("poll", this.id);
            host.abortAnalyzeReport(<PBIDesktopReport>this.doc.sourceData);
        }
        this.doc = null;

        super.destroy();
    }

    listen() {

        for (let type in this.pages) {
            let page = this.pages[type];
            page.on("sync", ()=> {
                this.sync(false);
            });
            page.on("deobfuscate", (dictionaryFile: File)=> {
                this.deobfuscate(dictionaryFile);
            });
        }

        if (this.doc.type == DocType.pbix) {
            pbiDesktop.on("poll", ()=>{
                // There's nothing to update before the model is loaded.
                if (!this.doc.loaded) return;

                const report = pbiDesktop.find(<PBIDesktopReport>this.doc.sourceData);
                const orphan = !report;
                if (report && this.doc.rename(report.name))
                    this.trigger("sync");

                if (orphan != this.doc.orphan) {
                    this.doc.orphan = orphan;
                    this.update();
                }

            }, this.id);
        }
    }

    showPage(type?: PageType) {

        if (type) {
            this.currentPage = this.pages[type];
            telemetry.trackPage(type);
        }
        
        if (!this.blockingScene) {
            if (!this.doc.loaded) {
                this.sync(true);
            } else { 
                for (let _type in this.pages)
                    this.pages[_type].hide();

                if (this.currentPage)
                    this.currentPage.show();
            }
        }
    }

    update() {
        for (let type in this.pages)
            this.pages[type].update();
            
        this.trigger("sync");
    }

    sync(initial: boolean) {
        if (this.syncing || this.loading) return;

        this.loading = initial;
        this.syncing = !initial;
        const action = (initial ? "loading" : "syncing");

        if (initial) {
            this.showBlockingScene(new LoaderScene(`${this.id}_loader`, this.element)); 
        }

        this.element.classList.add(action);
        __(`.disable-on-${action}`, this.element).forEach((div: HTMLElement) => {
            div.dataset[`disabledBefore${Utils.Text.ucfirst(action)}`] = String(div.hasAttribute("disabled"));
            div.toggleAttr("disabled", true);
        });
        
        this.doc.sync()
            .then(() => {
                if (this.destroyed) return;

                this.update();

                if (initial) {
                    this.trigger("load");
                    this.removeBlockingScene();
                    this.showPage();
                }
            })
            .catch((error: AppError) => {
                if (this.destroyed) return;

                const isReport = (this.doc.type == DocType.pbix);
                if (initial) {
                    const canRetry = (isReport || error.type == AppErrorType.Abort);

                    this.showBlockingScene(
                        new ErrorScene(`${this.id}_error-${error.type}`, this.element, error, null, 
                            canRetry ? ()=> { this.sync(true); } : null
                        )
                    );

                } else if (error.type != AppErrorType.Abort) {
                    // Keep the data of the last sync that worked.
                    new ErrorAlert(error).show();
                    logger.logError(error);

                    // If the report was closed, show it at once.
                    if (isReport)
                        pbiDesktop.poll();
                }
            })
            .finally(() => {
                this.syncing = false;
                this.loading = false;
                this.element.classList.remove(action);
                __(`.disable-on-${action}`, this.element).forEach((div: HTMLElement) => {
                    let disabledBeforeAction = div.dataset[`disabledBefore${Utils.Text.ucfirst(action)}`];
                    div.toggleAttr("disabled", disabledBeforeAction == "true");
                });
            });
    }

    deobfuscate(dictionaryFile: File) {
        if (this.syncing || this.loading) return;

        this.syncing = true;
        const action = "syncing";

        this.element.classList.add(action);
        __(`.disable-on-${action}`, this.element).forEach((div: HTMLElement) => {
            div.dataset[`disabledBefore${Utils.Text.ucfirst(action)}`] = String(div.hasAttribute("disabled"));
            div.toggleAttr("disabled", true);
        });

        this.doc.deobfuscate(dictionaryFile)
            .then(() => {
                this.update();
            })
            .catch((error: AppError) => {
                if (error.type != AppErrorType.Abort) {
                    const errorSceneId = `${this.id}_error-${error.type}`;
                    this.showBlockingScene(new ErrorScene(errorSceneId, this.element, error));
                }
            })
            .finally(() => {
                this.syncing = false;
                this.element.classList.remove(action);
                __(`.disable-on-${action}`, this.element).forEach((div: HTMLElement) => {
                    let disabledBeforeAction = div.dataset[`disabledBefore${Utils.Text.ucfirst(action)}`];
                    div.toggleAttr("disabled", disabledBeforeAction == "true");
                });
            });
    }

    showBlockingScene(scene: Scene) {
        this.removeBlockingScene();
        this.blockingScene = scene;
        scene.element.style.zIndex = "999";
        scene.show();
    }

    removeBlockingScene() {
        if (this.blockingScene) {
            this.blockingScene.element.remove();
            this.blockingScene = null;
        }
    }
}