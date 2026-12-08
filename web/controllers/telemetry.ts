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
    * @param details The connection string and the context values for telemetry items, from `GET /telemetry`.
    * Without a connection string, the build has no telemetry endpoint, so nothing is sent regardless of the
    * telemetry option.
    */
   constructor(private readonly details: TelemetryDetails) {

      this.idle = new Idle();
      this.enabled = false;
      if (!details.connectionString) return;

      this.applyConsent();

      // A change to the telemetry option takes effect immediately, whether it enables or disables telemetry
      optionsController.on("telemetryEnabled.change", () => this.applyConsent());

      window.addEventListener('beforeunload', () => this.destroy());
   }

   /**
    * Applies the telemetry option, which `getOption` reads from the `TelemetryEnabled` policy when that policy is
    * configured. When telemetry is enabled, creates the SDK instance if there isn't one, and tracks the `Start` event
    * once per page load. When it's disabled, nothing more is sent, and the items waiting to be sent are discarded.
    */
   private applyConsent() {
      this.enabled = optionsController.getOption("telemetryEnabled");

      if (this.enabled && !this.appInsights)
         this.appInsights = this.createSender();

      if (this.appInsights) {
         // The SDK reads `disableTelemetry` for each item and each send. While it's true, the SDK drops new items,
         // and a send clears the buffers, including their copy in session storage, without sending anything.
         // `flush` runs that send. This is the behavior of version 2.8.18, which package.json pins. Check it again
         // before changing the version. web/tests/controllers/telemetry.test.ts covers it
         this.appInsights.config.disableTelemetry = !this.enabled;
         if (!this.enabled)
            this.appInsights.flush(false);
      }

      this.trackAppOpen();
   }

   private createSender(): ApplicationInsights {

      // Configuration options: https://learn.microsoft.com/azure/azure-monitor/app/javascript-sdk-configuration.
      // These are the 1.0.x options. The SDK sends only the items that this class tracks, plus its own critical
      // internal errors as trace items, one of which contains the WebView2 user agent. Automatic collection is
      // disabled for unhandled exceptions, fetch and XMLHttpRequest calls, route changes, and page visit time. The
      // SDK sets no cookies. It keeps unsent items in session storage and sends them when the page is reloaded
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

      // The values come from the host, so the items from the web UI and from the host have the same user ID,
      // session ID, and version
      appInsights.context.application.ver = this.details.version;
      appInsights.context.session.id = this.details.sessionId;
      appInsights.context.user.id = this.details.userId;

      appInsights.addTelemetryInitializer((item: ITelemetryItem) => {
         // The SDK creates a page view performance item for the first page view on its own, so drop it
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
