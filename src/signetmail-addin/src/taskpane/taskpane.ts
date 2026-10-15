/**
 * Podokno z gumbi za ročno vstavljanje podpisa in predogledom.
 * Uporabno za preizkus in kot rezerva, kadar samodejni zagon ni na voljo.
 */

import { getSignatureContext } from "../shared/context";
import { getComposeKind, getUserEmail, insertSignature, loadSignature } from "../shared/office";
import { describe, fetchMyFields, saveMyFields, type MyField, type SignatureKind } from "../shared/signature";

function element<T extends HTMLElement>(id: string): T {
  const found = document.getElementById(id);
  if (!found) {
    throw new Error(`Manjka element #${id}`);
  }

  return found as T;
}

function setStatus(message: string, kind: "ok" | "error" | "info" = "info"): void {
  const status = element<HTMLParagraphElement>("status");
  status.textContent = message;
  status.className = `status ${kind === "info" ? "" : kind}`.trim();
}

function showPreview(html: string): void {
  // srcdoc v iframe s sandbox="" — nobena skripta iz podpisa se ne izvede.
  element<HTMLIFrameElement>("preview").srcdoc =
    `<!doctype html><meta charset="utf-8"><body style="margin:12px;background:#fff">${html}</body>`;
}

async function onInsert(kind: SignatureKind): Promise<void> {
  const buttons = [element<HTMLButtonElement>("insert-new"), element<HTMLButtonElement>("insert-reply")];
  buttons.forEach((b) => (b.disabled = true));
  setStatus("Pridobivam podpis …");

  try {
    const result = await insertSignature(await getSignatureContext(true), kind);
    showPreview(result.html);
    if (result.fromCache) {
      setStatus(`Vstavljen shranjen podpis (API ni dosegljiv: ${result.error ?? "neznana napaka"}).`, "error");
    } else {
      setStatus(`Podpis vstavljen · hash ${result.hash}`, "ok");
    }
  } catch (error) {
    setStatus(describe(error), "error");
  } finally {
    buttons.forEach((b) => (b.disabled = false));
  }
}

/** Ob odprtju podokna pokaže podpis, ki velja za to sporočilo, brez vstavljanja. */
async function loadPreview(): Promise<void> {
  try {
    const kind = await getComposeKind();
    // Tiho: okno za prijavo brez klika uporabnika bi brskalnik blokiral.
    const signature = await loadSignature(await getSignatureContext(false), kind);
    showPreview(signature.html);
    setStatus(`Trenutni ${kind === "reply" ? "kratek " : ""}podpis · hash ${signature.hash}`);
  } catch (error) {
    setStatus(describe(error), "error");
  }
}

/** Polja, ki jih uporabnik uredi sam: prikaže jih, če jih je lastnik določil. */
async function loadMine(): Promise<void> {
  try {
    const context = await getSignatureContext(false);
    const token = context.getToken ? await context.getToken().catch(() => undefined) : undefined;
    const fields = await fetchMyFields((i, init) => fetch(i, init), context.config, getUserEmail(), token);
    if (fields.length === 0) return;
    const form = element<HTMLFormElement>("mine-form");
    form.replaceChildren(...fields.map(field));
    element("mine").hidden = false;
  } catch {
    // Brez polj ali brez povezave: razdelek ostane skrit.
  }
}

function field(f: MyField): HTMLElement {
  const label = document.createElement("label");
  label.className = "field";
  const caption = document.createElement("span");
  caption.textContent = f.label;
  const input = document.createElement("input");
  input.name = f.key;
  input.maxLength = 200;
  input.value = f.value ?? "";
  label.append(caption, input);
  return label;
}

async function onSaveMine(): Promise<void> {
  const button = element<HTMLButtonElement>("mine-save");
  button.disabled = true;
  try {
    const values: Record<string, string> = {};
    element<HTMLFormElement>("mine-form")
      .querySelectorAll("input")
      .forEach((i) => (values[i.name] = i.value));
    const context = await getSignatureContext(true);
    const token = context.getToken ? await context.getToken() : undefined;
    await saveMyFields((i, init) => fetch(i, init), context.config, getUserEmail(), values, token);
    setStatus("Moji podatki so shranjeni. Vstavite podpis znova, da se posodobi.", "ok");
    void loadPreview();
  } catch (error) {
    setStatus(describe(error), "error");
  } finally {
    button.disabled = false;
  }
}

Office.onReady(() => {
  element("user").textContent = Office.context.mailbox?.userProfile?.emailAddress || "neznan uporabnik";
  void getSignatureContext(true).then(({ config }) => {
    const mode = config.auth ? " (prijava Entra ID)" : config.devAuth ? " (razvojna prijava)" : " (brez prijave)";
    element("api").textContent = config.apiBaseUrl + mode;
  });

  const insertNew = element<HTMLButtonElement>("insert-new");
  const insertReply = element<HTMLButtonElement>("insert-reply");
  insertNew.addEventListener("click", () => void onInsert("new"));
  insertReply.addEventListener("click", () => void onInsert("reply"));
  insertNew.disabled = false;
  insertReply.disabled = false;

  element<HTMLButtonElement>("mine-save").addEventListener("click", () => void onSaveMine());
  void loadPreview();
  void loadMine();
});
