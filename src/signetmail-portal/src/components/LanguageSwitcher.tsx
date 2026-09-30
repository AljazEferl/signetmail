import { Select } from "@fluentui/react-components";
import { languages, useI18n, type Lang } from "../i18n";

/** Izbira jezika vmesnika; izbira se shrani v brskalnik. */
export function LanguageSwitcher() {
  const { lang, setLang, t } = useI18n();
  return (
    <Select
      size="small"
      aria-label={t("lang.label")}
      value={lang}
      onChange={(_, data) => setLang(data.value as Lang)}
    >
      {languages.map((l) => (
        <option key={l.code} value={l.code}>
          {l.label}
        </option>
      ))}
    </Select>
  );
}
