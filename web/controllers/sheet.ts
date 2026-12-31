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
import { app, host, pbiDesktop, telemetry } from '../main';
import { PBIDesktopReport } from '../model/pbi-report';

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
        this.doc.close();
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
                this.sync(false, () => this.doc.deobfuscate(dictionaryFile));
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

    rename(name: string) {
        if (this.doc.rename(name))
            this.update();
    }

    // Loads the document. If it turns out to be open in another tab, that tab takes its place.
    private async loadDoc() {
        await this.doc.identify();
        if (this.destroyed || app.closeDuplicate(this.id)) return;

        await this.doc.sync();
    }

    sync(initial: boolean, load: () => Promise<unknown> = () => this.loadDoc()) {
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
        
        load()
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
                    const canRetry = (this.doc.type != DocType.vpax || error.type == AppErrorType.Abort);

                    this.showBlockingScene(
                        new ErrorScene(`${this.id}_error-${error.type}`, this.element, error, null, 
                            canRetry ? ()=> { this.sync(true); } : null
                        )
                    );

                } else if (error.type != AppErrorType.Abort) {
                    // Keep the data that the page already shows.
                    app.showError(error);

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