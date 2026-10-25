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

// Outlook na telefonu (in starejši odjemalci) handler poišče kot globalno funkcijo po imenu iz manifesta,
// novejši prek Office.actions.associate. Registriramo oboje in takoj, ne šele v Office.onReady:
// dogodek lahko pride, preden je onReady razrešen.
(globalThis as Record<string, unknown>).onNewMessageComposeHandler = onNewMessageComposeHandler;
function register(): void {
  try {
    Office.actions?.associate("onNewMessageComposeHandler", onNewMessageComposeHandler);
  } catch {
    // Office.actions še ni na voljo — poskusimo znova v onReady.
  }
}
register();
Office.onReady(register);
void diag(config.apiBaseUrl, "js:loaded");
