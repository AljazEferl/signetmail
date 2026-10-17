import { Button, Caption1, Field, Input, MessageBar, MessageBarBody, Select, Slider, Subtitle2, Switch, Textarea } from "@fluentui/react-components";
import { AddRegular, CheckmarkFilled, CodeRegular } from "@fluentui/react-icons";
import { useEffect, useMemo, useState, type ReactNode } from "react";
import { useI18n, type MessageKey } from "../i18n";
import { usePortal } from "../lib/context";
import {
  defaultDesign,
  FIELD_KEYS,
  FONTS,
  generateDesign,
  LAYOUTS,
  renderSample,
  SWATCHES,
  type DesignModel,
  type FontKey,
  type Layout,
} from "../lib/designer";
import type { LibraryImage } from "../lib/types";

/** Sličica podpisa (lokalni izris z vrednostmi izbrane osebe). */
function Thumb({ html }: { html: string }) {
  const doc = `<!doctype html><meta charset="utf-8"><body style="margin:14px;background:#fff;font-family:Arial,sans-serif;font-size:13px;color:#1f2937">${html}</body>`;
  return (
    <div className="designer-thumb" aria-hidden>
      <iframe sandbox="" srcDoc={doc} tabIndex={-1} title="" />
    </div>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="designer-section">
      <Subtitle2>{title}</Subtitle2>
      {children}
    </section>
  );
}

const absolute = (url: string) => new URL(url, window.location.origin).toString();

export function LayoutGallery({
  base,
  values,
  selected,
  onPick,
  onBlank,
}: {
  base: DesignModel;
  values: Record<string, string>;
  selected?: Layout;
  onPick: (layout: Layout) => void;
  /** Prazen podpis: začne od začetka v prostem urejevalniku. */
  onBlank?: () => void;
}) {
  const { t } = useI18n();
  const samples = useMemo(
    () => LAYOUTS.map((layout) => ({ layout, html: renderSample(generateDesign({ ...base, layout }).newHtml, values) })),
    [base, values],
  );
  return (
    <div className="designer-layouts">
      {samples.map(({ layout, html }) => (
        <button key={layout} type="button" className={`designer-layout${selected === layout ? " selected" : ""}`} onClick={() => onPick(layout)}>
          <Thumb html={html} />
          <span className="designer-layout-name">
            {selected === layout && <CheckmarkFilled />} {t(`designer.layout.${layout}` as MessageKey)}
          </span>
        </button>
      ))}
      {onBlank && (
        <button type="button" className="designer-layout blank" onClick={onBlank}>
          <span className="designer-thumb designer-blank" aria-hidden>
            <AddRegular />
            <span>{t("designer.blank.hint")}</span>
          </span>
          <span className="designer-layout-name">{t("designer.layout.blank")}</span>
        </button>
      )}
    </div>
  );
}

/**
 * Oblikovalec: podpis sestaviš s kliki (postavitev, barva, pisava, logotip, podatki, omrežja, gumb, pasica).
 * Vsaka sprememba takoj ustvari predlogo, ki jo predogled na desni izriše za izbrano osebo.
 */
export function SignatureDesigner({
  model,
  orgFields,
  values,
  disabled,
  handEdited,
  onChange,
  onStart,
  onDetach,
  onBlank,
}: {
  model: DesignModel | null;
  orgFields: Record<string, string>;
  values: Record<string, string>;
  disabled: boolean;
  handEdited: boolean;
  onChange: (model: DesignModel) => void;
  onStart: (layout: Layout) => void;
  onDetach: () => void;
  onBlank: () => void;
}) {
  const { t, lang } = useI18n();
  const { api } = usePortal();
  const [images, setImages] = useState<LibraryImage[]>([]);
  useEffect(() => {
    api
      .images()
      .then(setImages)
      .catch(() => setImages([]));
  }, [api]);

  const starter = useMemo(() => defaultDesign(orgFields, lang), [orgFields, lang]);

  if (!model) {
    return (
      <div className="designer stack">
        <div>
          <Subtitle2>{t("designer.start.title")}</Subtitle2>
          <Caption1 className="muted" style={{ display: "block", marginTop: 4 }}>
            {t("designer.start.intro")}
          </Caption1>
        </div>
        <LayoutGallery base={starter} values={values} onPick={disabled ? () => undefined : onStart} onBlank={disabled ? undefined : onBlank} />
      </div>
    );
  }

  const set = (patch: Partial<DesignModel>) => !disabled && onChange({ ...model, ...patch });
  const orgAccent = orgFields.accentColor;
  const swatches = [...new Set([...(orgAccent ? [orgAccent.toLowerCase()] : []), ...SWATCHES])];
  const logos = images.filter((i) => i.kind !== "banner");
  const banners = images.filter((i) => i.kind === "banner" || i.kind === "image");

  return (
    <div className={`designer stack${disabled ? " disabled" : ""}`}>
      {handEdited && (
        <MessageBar intent="warning">
          <MessageBarBody>{t("designer.handEdited")}</MessageBarBody>
        </MessageBar>
      )}

      <Section title={t("designer.section.layout")}>
        <LayoutGallery base={model} values={values} selected={model.layout} onPick={(layout) => set({ layout })} onBlank={disabled ? undefined : onBlank} />
      </Section>

      <Section title={t("designer.section.style")}>
        <Field label={t("designer.accent")}>
          <div className="designer-swatches">
            {swatches.map((color) => (
              <button
                key={color}
                type="button"
                className={`designer-swatch${model.accent.toLowerCase() === color ? " selected" : ""}`}
                style={{ background: color }}
                title={color === orgAccent?.toLowerCase() ? `${t("designer.orgAccent")} (${color})` : color}
                aria-label={color}
                onClick={() => set({ accent: color })}
              >
                {model.accent.toLowerCase() === color && <CheckmarkFilled />}
              </button>
            ))}
            <label className="designer-swatch custom" title={t("designer.customColor")}>
              <input type="color" value={model.accent} aria-label={t("designer.customColor")} onChange={(e) => set({ accent: e.target.value })} />
            </label>
          </div>
        </Field>
        <Field label={t("designer.textColor")}>
          <div className="designer-swatches">
            {["#1f2937", "#374151", "#111827", "#475569"].map((color) => (
              <button
                key={color}
                type="button"
                className={`designer-swatch${model.textColor.toLowerCase() === color ? " selected" : ""}`}
                style={{ background: color }}
                aria-label={`${t("designer.textColor")} ${color}`}
                onClick={() => set({ textColor: color })}
              >
                {model.textColor.toLowerCase() === color && <CheckmarkFilled />}
              </button>
            ))}
            <label className="designer-swatch custom" title={t("designer.customColor")}>
              <input type="color" value={model.textColor} aria-label={t("designer.customColor")} onChange={(e) => set({ textColor: e.target.value })} />
            </label>
          </div>
        </Field>
        <div className="row">
          <Field label={t("designer.font")} style={{ flex: 2 }}>
            <Select value={model.font} onChange={(_, d) => set({ font: d.value as FontKey })}>
              {(Object.keys(FONTS) as FontKey[]).map((key) => (
                <option key={key} value={key} style={{ fontFamily: FONTS[key].stack }}>
                  {FONTS[key].label}
                </option>
              ))}
            </Select>
          </Field>
          <Field label={t("designer.size")} style={{ flex: 1 }}>
            <Select value={String(model.size)} onChange={(_, d) => set({ size: Number(d.value) })}>
              {[12, 13, 14, 15].map((px) => (
                <option key={px} value={px}>
                  {px} px
                </option>
              ))}
            </Select>
          </Field>
        </div>
      </Section>

      <Section title={t("designer.section.logo")}>
        <div className="image-picker designer-images">
          <button type="button" className={!model.logo ? "selected" : undefined} onClick={() => set({ logo: "" })}>
            <span className="muted">{t("designer.logo.none")}</span>
          </button>
          {orgFields.logoUrl && (
            <button type="button" className={model.logo === "org" ? "selected" : undefined} title={t("designer.logo.org")} onClick={() => set({ logo: "org" })}>
              <img src={orgFields.logoUrl} alt={t("designer.logo.org")} />
            </button>
          )}
          {logos.map((image) => (
            <button
              key={image.id}
              type="button"
              className={model.logo === absolute(image.url) ? "selected" : undefined}
              title={image.originalName ?? image.fileName}
              onClick={() => set({ logo: absolute(image.url) })}
            >
              <img src={image.url} alt={image.originalName ?? ""} loading="lazy" />
            </button>
          ))}
        </div>
        {model.logo && (
          <Field label={t("designer.logo.width", { px: model.logoWidth })}>
            <Slider min={32} max={180} step={4} value={model.logoWidth} onChange={(_, d) => set({ logoWidth: d.value })} />
          </Field>
        )}
        <Caption1 className="muted">{t("designer.logo.libraryHint")}</Caption1>
      </Section>

      <Section title={t("designer.section.details")}>
        <div className="designer-chips">
          {FIELD_KEYS.map((key) => (
            <button
              key={key}
              type="button"
              className={`designer-chip${model.show[key] ? " on" : ""}`}
              aria-pressed={model.show[key]}
              onClick={() => set({ show: { ...model.show, [key]: !model.show[key] } })}
            >
              {model.show[key] && <CheckmarkFilled />} {t(`designer.field.${key}` as MessageKey)}
            </button>
          ))}
        </div>
        <Caption1 className="muted">{t("designer.details.hint")}</Caption1>
        <Field label={t("designer.labels")}>
          <div className="designer-segments">
            {(["letters", "words", "none"] as const).map((value) => (
              <button key={value} type="button" className={model.labels === value ? "on" : undefined} onClick={() => set({ labels: value })}>
                {t(`designer.labels.${value}`)}
              </button>
            ))}
          </div>
        </Field>
      </Section>

      <Section title={t("designer.section.social")}>
        <div className="designer-segments">
          {(["none", "badges", "text"] as const).map((value) => (
            <button key={value} type="button" className={model.social === value ? "on" : undefined} onClick={() => set({ social: value })}>
              {t(`designer.social.${value}`)}
            </button>
          ))}
        </div>
        <Caption1 className="muted">{t("designer.social.hint")}</Caption1>
      </Section>

      <Section title={t("designer.section.extras")}>
        <div className="row">
          <Field label={t("designer.cta.text")} style={{ flex: 1 }}>
            <Input value={model.ctaText} placeholder={t("designer.cta.placeholder")} onChange={(_, d) => set({ ctaText: d.value })} />
          </Field>
          <Field label={t("designer.cta.url")} style={{ flex: 1 }}>
            <Input value={model.ctaUrl} placeholder="https://" onChange={(_, d) => set({ ctaUrl: d.value })} />
          </Field>
        </div>
        <Field label={t("designer.banner")}>
          <div className="image-picker designer-images wide">
            <button type="button" className={!model.banner ? "selected" : undefined} onClick={() => set({ banner: "" })}>
              <span className="muted">{t("designer.banner.none")}</span>
            </button>
            {banners.map((image) => (
              <button
                key={image.id}
                type="button"
                className={model.banner === absolute(image.url) ? "selected" : undefined}
                title={image.originalName ?? image.fileName}
                onClick={() => set({ banner: absolute(image.url) })}
              >
                <img src={image.url} alt={image.originalName ?? ""} loading="lazy" />
              </button>
            ))}
          </div>
        </Field>
        {model.banner && (
          <Field label={t("designer.banner.link")}>
            <Input value={model.bannerLink} placeholder="https://" onChange={(_, d) => set({ bannerLink: d.value })} />
          </Field>
        )}
        <Switch label={t("designer.disclaimer")} checked={model.disclaimer} onChange={(_, d) => set({ disclaimer: d.checked })} />
      </Section>

      <Section title={t("designer.section.advanced")}>
        <Field label={t("designer.customHtml")} hint={t("designer.customHtml.hint")}>
          <Textarea
            value={model.customHtml}
            resize="vertical"
            rows={3}
            style={{ fontFamily: "Consolas, monospace" }}
            placeholder={'<a href="https://…" style="color:#0f6cbd">{{ user.my.linkedin }}</a>'}
            onChange={(_, d) => set({ customHtml: d.value })}
          />
        </Field>
        <div>
          <Button icon={<CodeRegular />} onClick={onDetach} disabled={disabled}>
            {t("designer.detach")}
          </Button>
          <Caption1 className="muted" style={{ display: "block", marginTop: 6 }}>
            {t("designer.detach.hint")}
          </Caption1>
        </div>
      </Section>

      <Caption1 className="muted">{t("designer.reply")}</Caption1>
      <MessageBar intent="success">
        <MessageBarBody>{t("designer.tip")}</MessageBarBody>
      </MessageBar>
    </div>
  );
}
