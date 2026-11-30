/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ApplicationInsights, ICustomProperties, IEventTelemetry, IExceptionTelemetry, IMetricTelemetry, IPageViewTelemetry, ITelemetryItem } from '@microsoft/applicationinsights-web'
import { Idle } from '../helpers/idle';
import { Utils } from '../helpers/utils';
import { optionsController, debug } from '../main';
import { TelemetryDetails } from '../generated/bravo';

/** The details of an error that the web UI reports as telemetry. */
export interface TrackedProblem {
   status?: number
   title?: string
   traceId?: string
}

export class Telemetry {

   appInsights: ApplicationInsights;
   appOpenTracked: boolean;
   enabled: boolean;
   history: string[] = [];
   idle: Idle;

   /**
    * @param details The connection string and the context values of the telemetry items, from `GET /telemetry`.
    * Without a connection string the build has no telemetry endpoint: nothing is sent, whatever the telemetry
    * option is.
    */
   constructor(private readonly details: TelemetryDetails) {

      this.idle = new Idle();
      this.enabled = false;
      if (!details.connectionString) return;

      this.applyConsent();

      // A change of the telemetry option applies immediately, whether it enables or disables telemetry
      optionsController.on("telemetryEnabled.change", () => this.applyConsent());

      window.addEventListener('beforeunload', () => this.destroy());
   }

   /**
    * Applies the telemetry option, which `getOption` reads from the `TelemetryEnabled` policy when that policy is
    * configured. Enabled: creates the SDK instance if there is none, and tracks the `Start` event once per page load.
    * Disabled: nothing more is sent, and the items that wait to be sent are discarded.
    */
   private applyConsent() {
      this.enabled = optionsController.getOption("telemetryEnabled");

      if (this.enabled && !this.appInsights)
         this.appInsights = this.createSender();

      if (this.appInsights) {
         // The SDK reads `disableTelemetry` for each item and for each send. While it is true, the SDK drops a new
         // item, and a send clears the buffers, including their copy in the session storage, without sending:
         // `flush` runs that send. This is the behavior of version 2.8.18, which package.json pins. Check it again
         // before changing the version: web/tests/controllers/telemetry.test.ts covers it
         this.appInsights.config.disableTelemetry = !this.enabled;
         if (!this.enabled)
            this.appInsights.flush(false);
      }

      this.trackAppOpen();
   }

   private createSender(): ApplicationInsights {

      // Configuration options: https://learn.microsoft.com/azure/azure-monitor/app/javascript-sdk-configuration.
      // These are the options of 1.0.x. The SDK sends only the items that this class tracks, and its own critical
      // internal errors as trace items, one of which contains the user agent of WebView2. Automatic collection is
      // disabled: unhandled exceptions, fetch and XMLHttpRequest calls, route changes and page visit time. The SDK
      // sets no cookie. It keeps the unsent items in the session storage, and sends them when the page is reloaded
      const appInsights = new ApplicationInsights({ config: {
         connectionString: this.details.connectionString,
         disableCookiesUsage: true,
         disableExceptionTracking: true,
         disablePageUnloadEvents: ["beforeunload", "unload", "visibilitychange", "pagehide"],
         disablePageShowEvents: ["pageshow", "visibilitychange"],
         disableFetchTracking: true,
         disableAjaxTracking: true,
         autoTrackPageVisitTime: false,
         enableAutoRouteTracking: false
      } });
      appInsights.loadAppInsights();

      // The values come from the host, so the items of the web UI and of the host have the same user ID, session
      // ID and version
      appInsights.context.application.ver = this.details.version;
      appInsights.context.session.id = this.details.sessionId;
      appInsights.context.user.id = this.details.userId;

      appInsights.addTelemetryInitializer((item: ITelemetryItem) => {
         // The SDK creates a page view performance item for the first page view on its own: drop it
         if (item.baseType === "PageviewPerformanceData")
            return false;

         item.data = { ...item.data, ...this.details.properties };
         debug.logTelemetry(item.baseType, item.baseData, item.data);
      });

      return appInsights;
   }

   trackAppOpen() {
      if (!this.enabled) return;
      if (this.appOpenTracked) return;

      this.track("Start");
      this.appOpenTracked = true;
   }

   trackAppClose() {
      if (!this.enabled) return;
      this.track("End");
   }

   trackError(problem: TrackedProblem, props?: ICustomProperties) {
      if (!this.enabled) return;

      const traceId = (problem.traceId ? problem.traceId : Utils.Text.uuid());
      const exception: IExceptionTelemetry = {
         id: traceId,
         exception: {
            name: String(problem.status),
            message: problem.title
         }
      };

      this.appInsights.trackException(exception, props);
   }

   track(eventName: string, props?: ICustomProperties) {
      if (!this.enabled) return;

      const event: IEventTelemetry = { name: eventName };

      this.appInsights.trackEvent(event, props);
   }

   trackPage(pageName: string) {
      if (!this.enabled) return;
      if (this.history.length && this.history[this.history.length - 1] == pageName) return;

      this.trackPageTime();
      this.history.push(pageName);

      const pageView: IPageViewTelemetry = { name: pageName };

      this.appInsights.trackPageView(pageView);
   }

   trackPreviousPage() {
      if (this.history.length > 1) {
         this.trackPage(this.history[this.history.length - 2]);
      }
   }

   trackPageTime() {
      if (!this.enabled) return;
      if (!this.history.length) return;

      const seconds = Math.round(this.idle.time / 1000);
      if (seconds) {
         const metric: IMetricTelemetry = { name: "PageVisitTime", average: seconds };
         const props: ICustomProperties = { "PageName": this.history[this.history.length - 1] };

         this.appInsights.trackMetric(metric, props);
      }
      this.idle.reset();
   }

   destroy() {
      this.trackPageTime();
      this.idle.destroy();
      this.trackAppClose();
      this.appInsights?.flush();
   }
}
