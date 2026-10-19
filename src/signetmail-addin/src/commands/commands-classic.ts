/**
 * Samodejni zagon v klasičnem Outlooku za Windows (JavaScript-only runtime).
 * Tu ni DOM-a, relativnih URL-jev ne MSAL-a (Nested App Auth ni podprt), zato samo nastavitve iz builda:
 * razvojna prijava ali podpis iz predpomnilnika. V produkciji podpis v klasični Outlook vstavlja Windows agent.
 */

import { config } from "../config";
import { describeError, diag } from "../shared/diag";
import { insertSignature } from "../shared/office";

async function onNewMessageComposeHandler(event: Office.AddinCommands.Event): Promise<void> {
  await diag(config.apiBaseUrl, "js:start");
  try {
    const result = await insertSignature({ config });
    await diag(config.apiBaseUrl, `js:ok:${result.fromCache ? "cache" : "api"}`);
  } catch (error) {
    console.error("SignetMail: podpisa ni bilo mogoče vstaviti", error);
    await diag(config.apiBaseUrl, `js:error:${describeError(error)}`);
  } finally {
    event.completed();
  }
}

Office.onReady(() => {
  Office.actions?.associate("onNewMessageComposeHandler", onNewMessageComposeHandler);
});
