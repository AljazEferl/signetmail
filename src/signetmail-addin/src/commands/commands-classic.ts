/**
 * Samodejni zagon v klasičnem Outlooku za Windows (JavaScript-only runtime).
 * Tu ni DOM-a, relativnih URL-jev ne MSAL-a (Nested App Auth ni podprt), zato samo nastavitve iz builda:
 * razvojna prijava ali podpis iz predpomnilnika. V produkciji podpis v klasični Outlook vstavlja Windows agent.
 */

import { config } from "../config";
import { insertSignature } from "../shared/office";

async function onNewMessageComposeHandler(event: Office.AddinCommands.Event): Promise<void> {
  try {
    await insertSignature({ config });
  } catch (error) {
    console.error("SignetMail: podpisa ni bilo mogoče vstaviti", error);
  } finally {
    event.completed();
  }
}

Office.onReady(() => {
  Office.actions?.associate("onNewMessageComposeHandler", onNewMessageComposeHandler);
});
