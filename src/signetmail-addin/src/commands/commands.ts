/**
 * Samodejni zagon (event-based activation): Outlook pokliče onNewMessageComposeHandler,
 * ko uporabnik odpre nov mail, odgovor ali posredovanje — brez klika na gumb.
 *
 * Datoteka teče v dveh okoljih:
 *  - HTML runtime (novi Outlook, Outlook na spletu, Mac) prek commands.html
 *  - JavaScript-only runtime (klasični Outlook za Windows) neposredno kot commands.js
 * Zato tu ne sme biti dostopa do DOM-a.
 */

import { insertSignature } from "../shared/office";

async function onNewMessageComposeHandler(event: Office.AddinCommands.Event): Promise<void> {
  try {
    await insertSignature();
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
