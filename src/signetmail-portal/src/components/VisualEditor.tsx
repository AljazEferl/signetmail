import {
  Button,
  Caption1,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Field,
  Input,
  Select,
  Toolbar,
  ToolbarButton,
  ToolbarDivider,
  Tooltip,
} from "@fluentui/react-components";
import {
  ArrowRedoRegular,
  ArrowUndoRegular,
  ImageRegular,
  LinkRegular,
  TextBoldRegular,
  TextClearFormattingRegular,
  TextItalicRegular,
  TextUnderlineRegular,
} from "@fluentui/react-icons";
import { forwardRef, useCallback, useEffect, useImperativeHandle, useRef, useState } from "react";
import { useI18n } from "../i18n";
import { usePortal } from "../lib/context";
import type { LibraryImage } from "../lib/types";
import { applyValues, fromEditable, toEditable } from "../lib/visual";

export interface VisualEditorHandle {
  /** Vstavi HTML (Liquid se zaščiti) na mesto kazalca. */
  insertHtml: (html: string) => void;
}

const FRAME_STYLE = `
  html{background:#fff}
  body{margin:12px;min-height:220px;font:14px Calibri,Arial,sans-serif;color:#1f2937;outline:none;word-wrap:break-word}
  img{max-width:100%}
  body:empty::before{content:attr(data-placeholder);color:#9ca3af;pointer-events:none}
  .sm-field{background:rgba(59,130,246,.10);box-shadow:inset 0 -2px 0 rgba(59,130,246,.45);border-radius:2px;padding:0 1px;white-space:nowrap;user-select:all;cursor:default;transition:background .15s}
  .sm-field:hover{background:rgba(59,130,246,.22)}
  .sm-field.sm-empty{font:italic 11px/16px Consolas,monospace;color:#64748b;background:rgba(100,116,139,.10);box-shadow:none;padding:0 4px}
`;

const FONT_SIZES = [11, 12, 13, 14, 16, 18, 20];

/**
 * Vizualno urejanje podpisa (contentEditable v iframe brez skript). Polja Liquid so čipi, pogoji ostanejo na svojem mestu.
 * Spremembe se v HTML zapišejo SAMO, ko uporabnik kaj uredi — odpiranje ne spremeni kode.
 */
const VisualEditor = forwardRef<
  VisualEditorHandle,
  { body: string; css: string; disabled?: boolean; label: string; onChange: (body: string) => void; values?: Record<string, string> }
>(
  function VisualEditor({ body, css, disabled = false, label, onChange, values }, ref) {
    const { t } = useI18n();
    const frame = useRef<HTMLIFrameElement>(null);
    const lastEmitted = useRef<string | null>(null);
    const timer = useRef<number | undefined>(undefined);
    const savedRange = useRef<Range | null>(null);
    const changeRef = useRef(onChange);
    changeRef.current = onChange;

    // iframe se na novo ustvari le, ko se HTML spremeni od zunaj (npr. urejanje v zavihku HTML); lastna urejanja ga ne ponastavijo.
    const [srcDoc, setSrcDoc] = useState("");
    const cssRef = useRef(css);
    cssRef.current = css;
    useEffect(() => {
      if (lastEmitted.current === body) return;
      lastEmitted.current = body;
      setSrcDoc(`<!doctype html><meta charset="utf-8"><style>${FRAME_STYLE}</style><style id="sm-css">${cssRef.current}</style><body>${toEditable(body)}</body>`);
    }, [body]);

    // CSS iz zavihka CSS se v okvirju posodablja sproti, brez izgube kazalca.
    useEffect(() => {
      const style = frame.current?.contentDocument?.getElementById("sm-css");
      if (style) style.textContent = css;
    }, [css]);

    const doc = () => frame.current?.contentDocument ?? null;

    // Prave vrednosti izbranega uporabnika v čipih in atributih (npr. barva iz {{ accent }}).
    const valuesRef = useRef(values);
    valuesRef.current = values;
    useEffect(() => {
      const d = frame.current?.contentDocument;
      if (d?.body && values) applyValues(d, values);
    }, [values]);

    const emit = useCallback(() => {
      window.clearTimeout(timer.current);
      timer.current = window.setTimeout(() => {
        const d = frame.current?.contentDocument;
        if (!d) return;
        const html = fromEditable(d.body.innerHTML).replace(/^\s+/, "");
        lastEmitted.current = html;
        changeRef.current(html);
      }, 150);
    }, []);

    useEffect(() => () => window.clearTimeout(timer.current), []);

    const onLoad = () => {
      const d = doc();
      if (!d) return;
      d.body.contentEditable = disabled ? "false" : "true";
      d.body.dataset.placeholder = t("visual.empty");
      if (valuesRef.current) applyValues(d, valuesRef.current);
      d.execCommand("styleWithCSS", false, "true");
      d.body.addEventListener("input", emit);
      // Prilepi se samo besedilo: vsebina iz Worda/spleta bi prinesla kup tujega HTML-ja.
      d.body.addEventListener("paste", (event) => {
        event.preventDefault();
        const text = event.clipboardData?.getData("text/plain") ?? "";
        d.execCommand("insertText", false, text);
      });
      const remember = () => {
        const selection = d.getSelection();
        if (selection && selection.rangeCount > 0) savedRange.current = selection.getRangeAt(0).cloneRange();
      };
      d.addEventListener("selectionchange", remember);
    };

    const restoreSelection = () => {
      const d = doc();
      if (!d) return;
      frame.current?.contentWindow?.focus();
      const selection = d.getSelection();
      if (selection && savedRange.current) {
        selection.removeAllRanges();
        selection.addRange(savedRange.current);
      }
    };

    /** Polja ({{ … }}) so nespremenljiva (contenteditable=false), zato jih execCommand ne oblikuje: oblikujemo jih sami z ovojnico. */
    const selectedChips = (): HTMLElement[] => {
      const d = doc();
      const selection = d?.getSelection();
      if (!d || !selection || selection.rangeCount === 0) return [];
      const range = selection.getRangeAt(0);
      return Array.from(d.querySelectorAll<HTMLElement>(".sm-field")).filter((el) => range.intersectsNode(el));
    };

    const INLINE_TAGS: Record<string, string> = { bold: "b", italic: "i", underline: "u" };

    const isFormatted = (el: HTMLElement, name: string): boolean => {
      const view = el.ownerDocument.defaultView;
      if (!view) return false;
      if (name === "bold") {
        const weight = view.getComputedStyle(el).fontWeight;
        return weight === "bold" || Number.parseInt(weight, 10) >= 600;
      }
      if (name === "italic") return view.getComputedStyle(el).fontStyle === "italic";
      for (let node: HTMLElement | null = el; node; node = node.parentElement) {
        if (view.getComputedStyle(node).textDecorationLine.includes("underline")) return true;
      }
      return false;
    };

    const unwrapIfOnly = (chip: HTMLElement, match: (el: HTMLElement) => boolean): boolean => {
      const parent = chip.parentElement;
      if (!parent || parent === chip.ownerDocument.body || !match(parent) || parent.childNodes.length !== 1) return false;
      parent.replaceWith(chip);
      return true;
    };

    const formatChip = (chip: HTMLElement, name: string, wanted: boolean, value?: string) => {
      const d = chip.ownerDocument;
      const wrap = (tag: string, style?: Partial<CSSStyleDeclaration>) => {
        const wrapper = d.createElement(tag);
        if (style) Object.assign(wrapper.style, style);
        chip.replaceWith(wrapper);
        wrapper.appendChild(chip);
      };
      const tag = INLINE_TAGS[name];
      if (tag) {
        if (isFormatted(chip, name) === wanted) return;
        if (wanted) wrap(tag);
        else if (!unwrapIfOnly(chip, (el) => ["B", "STRONG", "I", "EM", "U"].includes(el.tagName) || el.tagName === "SPAN")) {
          if (name === "bold") wrap("span", { fontWeight: "normal" });
          if (name === "italic") wrap("span", { fontStyle: "normal" });
        }
        return;
      }
      if (name === "foreColor" && value) {
        unwrapIfOnly(chip, (el) => el.tagName === "SPAN" && !!el.style.color);
        wrap("span", { color: value });
      }
      if (name === "fontSizePx" && value) {
        unwrapIfOnly(chip, (el) => el.tagName === "SPAN" && !!el.style.fontSize);
        wrap("span", { fontSize: `${value}px` });
      }
      if (name === "removeFormat") unwrapIfOnly(chip, (el) => ["B", "STRONG", "I", "EM", "U", "SPAN"].includes(el.tagName));
    };

    const command = (name: string, value?: string) => {
      const d = doc();
      if (!d || disabled) return;
      restoreSelection();
      const chips = ["bold", "italic", "underline", "foreColor", "removeFormat"].includes(name) ? selectedChips() : [];
      // Želeno stanje preklopa določimo pred ukazom: če so vsa polja že oblikovana, jih odstranimo.
      const wanted = chips.length > 0 && INLINE_TAGS[name] ? !chips.every((chip) => isFormatted(chip, name)) : true;
      d.execCommand(name, false, value);
      chips.forEach((chip) => formatChip(chip, name, wanted, value));
      emit();
    };

    const applySize = (px: number) => {
      const d = doc();
      if (!d || disabled) return;
      restoreSelection();
      const chips = selectedChips();
      d.execCommand("fontSize", false, "7");
      d.querySelectorAll<HTMLElement>('font[size="7"], span[style*="xxx-large"]').forEach((el) => {
        el.removeAttribute("size");
        el.style.fontSize = `${px}px`;
      });
      chips.forEach((chip) => formatChip(chip, "fontSizePx", true, String(px)));
      emit();
    };

    const insertHtml = (html: string) => {
      const d = doc();
      if (!d || disabled) return;
      restoreSelection();
      const selection = d.getSelection();
      const fragmentHtml = toEditable(html);
      let range = selection && selection.rangeCount > 0 ? selection.getRangeAt(0) : null;
      if (!range || !d.body.contains(range.commonAncestorContainer)) {
        range = d.createRange();
        range.selectNodeContents(d.body);
        range.collapse(false);
      }
      range.deleteContents();
      const fragment = range.createContextualFragment(fragmentHtml);
      const last = fragment.lastChild;
      range.insertNode(fragment);
      if (valuesRef.current) applyValues(d, valuesRef.current);
      if (last) {
        range.setStartAfter(last);
        range.collapse(true);
        selection?.removeAllRanges();
        selection?.addRange(range);
        savedRange.current = range.cloneRange();
      }
      emit();
    };

    useImperativeHandle(ref, () => ({ insertHtml }));

    const { api } = usePortal();
    const [library, setLibrary] = useState<LibraryImage[]>([]);
    const [dialog, setDialog] = useState<"link" | "image" | null>(null);
    const [url, setUrl] = useState("https://");
    const [width, setWidth] = useState("96");
    const [alt, setAlt] = useState("");

    const openDialog = (kind: "link" | "image") => {
      setUrl("https://");
      setAlt("");
      setDialog(kind);
      if (kind === "image") void api.images().then((list) => setLibrary(list.filter((i) => i.kind !== "banner"))).catch(() => setLibrary([]));
    };

    const confirmDialog = () => {
      const kind = dialog;
      setDialog(null);
      if (!kind || !/^https?:\/\/\S+$/i.test(url.trim())) return;
      if (kind === "link") command("createLink", url.trim());
      else {
        const safeAlt = alt.replace(/"/g, "&quot;");
        insertHtml(`<img src="${url.trim()}" alt="${safeAlt}" width="${Number.parseInt(width, 10) || 96}" style="display:block;border:0">`);
      }
    };

    // Gumbi ne smejo vzeti fokusa iz okvirja, sicer se izbor izgubi.
    const keepFocus = (event: React.MouseEvent) => event.preventDefault();

    return (
      <div className="visual-editor">
        {!disabled && (
          <Toolbar size="small" aria-label={t("visual.toolbar")} className="visual-toolbar">
            <Tooltip content={t("visual.bold")} relationship="label">
              <ToolbarButton icon={<TextBoldRegular />} onMouseDown={keepFocus} onClick={() => command("bold")} />
            </Tooltip>
            <Tooltip content={t("visual.italic")} relationship="label">
              <ToolbarButton icon={<TextItalicRegular />} onMouseDown={keepFocus} onClick={() => command("italic")} />
            </Tooltip>
            <Tooltip content={t("visual.underline")} relationship="label">
              <ToolbarButton icon={<TextUnderlineRegular />} onMouseDown={keepFocus} onClick={() => command("underline")} />
            </Tooltip>
            <ToolbarDivider />
            <Select
              size="small"
              aria-label={t("visual.size")}
              value=""
              onChange={(_, d) => d.value && applySize(Number(d.value))}
              onMouseDown={() => undefined}
              style={{ minWidth: 76 }}
            >
              <option value="">{t("visual.size")}</option>
              {FONT_SIZES.map((px) => (
                <option key={px} value={px}>
                  {px} px
                </option>
              ))}
            </Select>
            <label className="color-pick" title={t("visual.color")}>
              <span className="muted">A</span>
              <input type="color" aria-label={t("visual.color")} defaultValue="#1f2937" onMouseDown={() => undefined} onChange={(e) => command("foreColor", e.target.value)} />
            </label>
            <ToolbarDivider />
            <Tooltip content={t("visual.link")} relationship="label">
              <ToolbarButton icon={<LinkRegular />} onMouseDown={keepFocus} onClick={() => openDialog("link")} />
            </Tooltip>
            <Tooltip content={t("visual.image")} relationship="label">
              <ToolbarButton icon={<ImageRegular />} onMouseDown={keepFocus} onClick={() => openDialog("image")} />
            </Tooltip>
            <Tooltip content={t("visual.clear")} relationship="label">
              <ToolbarButton icon={<TextClearFormattingRegular />} onMouseDown={keepFocus} onClick={() => command("removeFormat")} />
            </Tooltip>
            <ToolbarDivider />
            <Tooltip content={t("visual.undo")} relationship="label">
              <ToolbarButton icon={<ArrowUndoRegular />} onMouseDown={keepFocus} onClick={() => command("undo")} />
            </Tooltip>
            <Tooltip content={t("visual.redo")} relationship="label">
              <ToolbarButton icon={<ArrowRedoRegular />} onMouseDown={keepFocus} onClick={() => command("redo")} />
            </Tooltip>
          </Toolbar>
        )}
        <iframe ref={frame} className="visual-frame" sandbox="allow-same-origin" srcDoc={srcDoc} title={label} onLoad={onLoad} />
        <Caption1 className="muted">{t("visual.hint")}</Caption1>

        <Dialog open={dialog !== null} onOpenChange={(_, d) => !d.open && setDialog(null)}>
          <DialogSurface>
            <DialogBody>
              <DialogTitle>{dialog === "image" ? t("visual.imageTitle") : t("visual.linkTitle")}</DialogTitle>
              <DialogContent className="stack">
                {dialog === "image" && library.length > 0 && (
                  <Field label={t("visual.imageLibrary")}>
                    <div className="image-picker">
                      {library.map((image) => (
                        <button
                          type="button"
                          key={image.id}
                          className={image.url === url ? "selected" : undefined}
                          title={image.originalName ?? image.fileName}
                          onClick={() => {
                            setUrl(new URL(image.url, window.location.origin).toString());
                            setAlt(image.originalName?.replace(/\.[^.]+$/, "") ?? "");
                          }}
                        >
                          <img src={image.url} alt={image.originalName ?? ""} loading="lazy" />
                        </button>
                      ))}
                    </div>
                  </Field>
                )}
                <Field label={dialog === "image" ? t("visual.imageUrl") : t("visual.linkUrl")} hint={dialog === "image" ? t("visual.imageHint") : undefined}>
                  <Input value={url} onChange={(_, d) => setUrl(d.value)} />
                </Field>
                {dialog === "image" && (
                  <div className="row">
                    <Field label={t("visual.imageAlt")} style={{ flex: 2 }}>
                      <Input value={alt} onChange={(_, d) => setAlt(d.value)} />
                    </Field>
                    <Field label={t("visual.imageWidth")} style={{ flex: 1 }}>
                      <Input type="number" value={width} onChange={(_, d) => setWidth(d.value)} />
                    </Field>
                  </div>
                )}
              </DialogContent>
              <DialogActions>
                <Button onClick={() => setDialog(null)}>{t("common.cancel")}</Button>
                <Button appearance="primary" onClick={confirmDialog} disabled={!/^https?:\/\/\S+$/i.test(url.trim())}>
                  {t("visual.apply")}
                </Button>
              </DialogActions>
            </DialogBody>
          </DialogSurface>
        </Dialog>
      </div>
    );
  },
);

export default VisualEditor;
