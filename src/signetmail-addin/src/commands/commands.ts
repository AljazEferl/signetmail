/**
 * Samodejni zagon (event-based activation) v HTML runtimu — novi Outlook, Outlook na spletu, Mac:
 * Outlook pokliče onNewMessageComposeHandler, ko uporabnik odpre nov mail, odgovor ali posredovanje.
 * Prijava je samo tiha (okna za prijavo v samodejnem zagonu ni); brez žetona se vstavi podpis iz predpomnilnika.
 *
 * Klasični Outlook za Windows (JS-only runtime) uporablja commands-classic.ts.
 */

import { getSignatureContext } from "../shared/context";
import { insertSignature } from "../shared/office";

async function onNewMessageComposeHandler(event: Office.AddinCommands.Event): Promise<void> {
  try {
    await insertSignature(await getSignatureContext(false));
  } catch (error) {
    // Brez API-ja in brez predpomnilnika uporabnika ne motimo — sporočilo ostane brez podpisa.
    console.error("SignetMail: podpisa ni bilo mogoče vstaviti", error);
  } finally {
    // Outlooku vedno sporočimo, da smo končali, sicer handler visi do časovne omejitve.
    event.completed();
  }
}

Office.onReady(() => {
  // Office.actions obstaja samo v novejših odjemalcih; starejši ga ignorirajo.
  Office.actions?.associate("onNewMessageComposeHandler", onNewMessageComposeHandler);
});
