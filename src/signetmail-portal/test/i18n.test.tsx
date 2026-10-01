import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { LanguageSwitcher } from "../src/components/LanguageSwitcher";
import { DEFAULT_LANG, LanguageProvider, STORAGE_KEY, readStoredLang, translate, useI18n, type Lang, type MessageKey } from "../src/i18n";
import * as access from "../src/i18n/messages/access";
import * as app from "../src/i18n/messages/app";
import * as audit from "../src/i18n/messages/audit";
import * as check from "../src/i18n/messages/check";
import * as common from "../src/i18n/messages/common";
import * as editor from "../src/i18n/messages/editor";
import * as importing from "../src/i18n/messages/importing";
import * as organizations from "../src/i18n/messages/organizations";
import * as rules from "../src/i18n/messages/rules";
import * as signatures from "../src/i18n/messages/signatures";

const modules = { access, app, audit, check, common, editor, importing, organizations, rules, signatures };

beforeEach(() => window.localStorage.clear());
afterEach(cleanup);

describe("messages", () => {
  const placeholders = (text: string) => [...text.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort();

  for (const [name, mod] of Object.entries(modules)) {
    it(`${name}: English and Slovenian have the same keys, non-empty text and the same placeholders`, () => {
      const en = mod.en as Record<string, string>;
      const sl = mod.sl as Record<string, string>;
      expect(Object.keys(sl).sort()).toEqual(Object.keys(en).sort());
      for (const key of Object.keys(en)) {
        expect(en[key].trim(), key).not.toBe("");
        expect(sl[key].trim(), key).not.toBe("");
        expect(placeholders(sl[key]), key).toEqual(placeholders(en[key]));
      }
    });
  }

  it("has no key defined in two files", () => {
    const all = Object.values(modules).flatMap((m) => Object.keys(m.en));
    expect(new Set(all).size).toBe(all.length);
  });
});

describe("translate", () => {
  it("interpolates parameters and leaves unknown ones untouched", () => {
    expect(translate("en", "app.noAccess.body", { upn: "a@b.si" })).toContain("a@b.si");
    expect(translate("en", "app.noAccess.body")).toContain("{upn}");
  });

  it("returns the key for an unknown message instead of failing", () => {
    expect(translate("sl", "no.such.key" as MessageKey)).toBe("no.such.key");
  });
});

describe("language selection", () => {
  it("defaults to English and ignores unknown stored values", () => {
    expect(DEFAULT_LANG).toBe("en");
    expect(readStoredLang()).toBe("en");
    window.localStorage.setItem(STORAGE_KEY, "de");
    expect(readStoredLang()).toBe("en");
  });

  it("switches the language, remembers it and updates the document language", () => {
    function Title() {
      const { t } = useI18n();
      return <h1>{t("nav.signatures")}</h1>;
    }
    render(
      <LanguageProvider>
        <Title />
        <LanguageSwitcher />
      </LanguageProvider>,
    );
    expect(screen.getByRole("heading").textContent).toBe("Signatures");
    expect(document.documentElement.lang).toBe("en");

    fireEvent.change(screen.getByLabelText("Language"), { target: { value: "sl" satisfies Lang } });
    expect(screen.getByRole("heading").textContent).toBe("Podpisi");
    expect(document.documentElement.lang).toBe("sl");
    expect(window.localStorage.getItem(STORAGE_KEY)).toBe("sl");
    expect(readStoredLang()).toBe("sl");
  });
});
