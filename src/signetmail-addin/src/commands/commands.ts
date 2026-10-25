/**
 * Samodejni zagon (event-based activation) v HTML runtimu — novi Outlook, Outlook na spletu, Mac:
 * Outlook pokliče onNewMessageComposeHandler, ko uporabnik odpre nov mail, odgovor ali posredovanje.
 * Prijava je samo tiha (okna za prijavo v samodejnem zagonu ni); brez žetona se vstavi podpis iz predpomnilnika.
 *
 * Klasični Outlook za Windows (JS-only runtime) uporablja commands-classic.ts.
 */

import { getSignatureContext } from "../shared/context";
import { describeError, diag } from "../shared/diag";
import { insertSignature } from "../shared/office";

async function onNewMessageComposeHandler(event: Office.AddinCommands.Event): Promise<void> {
  let apiBaseUrl = "";
  try {
    const context = await getSignatureContext(false);
    apiBaseUrl = context.config.apiBaseUrl;
    // Diagnostika samo na telefonu: tam ni konzole, namizje pa bi po nepotrebnem obremenjevalo strežnik.
    const mobile = Office.context.platform === Office.PlatformType.iOS || Office.context.platform === Office.PlatformType.Android;
    if (mobile) await diag(apiBaseUrl, "html:start");
    const result = await insertSignature(context);
    if (mobile) await diag(apiBaseUrl, `html:ok:${result.fromCache ? "cache" : "api"}`);
  } catch (error) {
    // Brez API-ja in brez predpomnilnika uporabnika ne motimo — sporočilo ostane brez podpisa.
    console.error("SignetMail: podpisa ni bilo mogoče vstaviti", error);
    await diag(apiBaseUrl, `html:error:${describeError(error)}`);
  } finally {
    // Outlooku vedno sporočimo, da smo končali, sicer handler visi do časovne omejitve.
    event.completed();
  }
}

// Globalno ime za odjemalce, ki handler iščejo po imenu; associate takoj in še enkrat v onReady.
(globalThis as Record<string, unknown>).onNewMessageComposeHandler = onNewMessageComposeHandler;
function register(): void {
  try {
    // Office.actions obstaja samo v novejših odjemalcih; starejši ga ignorirajo.
    Office.actions?.associate("onNewMessageComposeHandler", onNewMessageComposeHandler);
  } catch {
    // še ni na voljo
  }
}
register();
Office.onReady(register);
