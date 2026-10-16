/**
 * Preprosta večjezičnost portala (brez knjižnice): angleščina je privzeta, izbira jezika se
 * shrani v brskalnik. Sporočila so po straneh v i18n/messages/*; slovenski slovar mora imeti
 * enake ključe kot angleški (preveri prevajalnik).
 */

import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import * as app from "./messages/app";
import * as access from "./messages/access";
import * as audience from "./messages/audience";
import * as audit from "./messages/audit";
import * as check from "./messages/check";
import * as common from "./messages/common";
import * as editor from "./messages/editor";
import * as importing from "./messages/importing";
import * as google from "./messages/google";
import * as connections from "./messages/connections";
import * as onboarding from "./messages/onboarding";
import * as platform from "./messages/platform";
import * as license from "./messages/license";
import * as organizations from "./messages/organizations";
import * as campaigns from "./messages/campaigns";
import * as rules from "./messages/rules";
import * as signatures from "./messages/signatures";
import * as tools from "./messages/tools";
import * as overview from "./messages/overview";
import * as images from "./messages/images";
import * as notifications from "./messages/notifications";
import * as designer from "./messages/designer";

export type Lang = "en" | "sl";
export const languages: { code: Lang; label: string; locale: string }[] = [
  { code: "en", label: "English", locale: "en-GB" },
  { code: "sl", label: "Slovenščina", locale: "sl-SI" },
];

const en = { ...common.en, ...app.en, ...signatures.en, ...editor.en, ...importing.en, ...campaigns.en, ...rules.en, ...check.en, ...organizations.en, ...access.en, ...audit.en, ...audience.en, ...tools.en, ...license.en, ...google.en, ...connections.en, ...onboarding.en, ...platform.en, ...overview.en, ...images.en, ...notifications.en, ...designer.en };
export type MessageKey = keyof typeof en;
const sl: Record<MessageKey, string> = { ...common.sl, ...app.sl, ...signatures.sl, ...editor.sl, ...importing.sl, ...campaigns.sl, ...rules.sl, ...check.sl, ...organizations.sl, ...access.sl, ...audit.sl, ...audience.sl, ...tools.sl, ...license.sl, ...google.sl, ...connections.sl, ...onboarding.sl, ...platform.sl, ...overview.sl, ...images.sl, ...notifications.sl, ...designer.sl };
const dictionaries: Record<Lang, Record<MessageKey, string>> = { en, sl };

export const DEFAULT_LANG: Lang = "en";
export const STORAGE_KEY = "signetmail.lang";

export type Params = Record<string, string | number>;

export function translate(lang: Lang, key: MessageKey, params?: Params): string {
  const text = dictionaries[lang][key] ?? en[key] ?? key;
  return params ? text.replace(/\{(\w+)\}/g, (whole, name: string) => (name in params ? String(params[name]) : whole)) : text;
}

export function readStoredLang(): Lang {
  try {
    const stored = window.localStorage.getItem(STORAGE_KEY);
    if (stored === "en" || stored === "sl") return stored;
  } catch {
    // brskalnik brez dostopa do shrambe: ostane privzeti jezik
  }
  return DEFAULT_LANG;
}

export interface I18n {
  lang: Lang;
  /** Oznaka jezika za oblikovanje števil in datumov (npr. sl-SI). */
  locale: string;
  setLang: (lang: Lang) => void;
  t: (key: MessageKey, params?: Params) => string;
  /** Datum in ura v izbranem jeziku (npr. 30/09/2026, 12:56). */
  formatDateTime: (iso: string) => string;
}

function build(lang: Lang, setLang: (lang: Lang) => void): I18n {
  const locale = languages.find((l) => l.code === lang)?.locale ?? "en-GB";
  return {
    lang,
    locale,
    setLang,
    t: (key, params) => translate(lang, key, params),
    formatDateTime: (iso) => {
      // API vrača UTC brez oznake pasu; brez "Z" bi brskalnik čas razumel kot lokalni.
      const date = new Date(/(Z|[+-]\d\d:?\d\d)$/.test(iso) ? iso : `${iso}Z`);
      return Number.isNaN(date.getTime()) ? iso : date.toLocaleString(locale, { dateStyle: "short", timeStyle: "short" });
    },
  };
}

// Brez ponudnika (npr. v testih posamezne komponente) velja privzeta angleščina.
const Context = createContext<I18n>(build(DEFAULT_LANG, () => undefined));

export function useI18n(): I18n {
  return useContext(Context);
}

export function LanguageProvider({ children, initial }: { children: ReactNode; initial?: Lang }) {
  const [lang, setLangState] = useState<Lang>(() => initial ?? readStoredLang());

  const setLang = useCallback((next: Lang) => {
    setLangState(next);
    try {
      window.localStorage.setItem(STORAGE_KEY, next);
    } catch {
      // ni shrambe: jezik velja do osvežitve
    }
  }, []);

  useEffect(() => {
    document.documentElement.lang = lang;
    document.title = translate(lang, "app.documentTitle");
  }, [lang]);

  const value = useMemo(() => build(lang, setLang), [lang, setLang]);
  return <Context.Provider value={value}>{children}</Context.Provider>;
}
