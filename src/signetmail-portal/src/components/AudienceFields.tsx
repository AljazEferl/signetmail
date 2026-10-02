import { Button, Caption1, Combobox, Field, Input, MessageBar, MessageBarBody, Option, Tab, TabList, Tag, TagGroup } from "@fluentui/react-components";
import { useEffect, useState } from "react";
import { PersonPicker } from "./common";
import { useI18n, type I18n } from "../i18n";
import { usePortal } from "../lib/context";
import type { AudienceGroup, AudienceInput } from "../lib/types";

type Mode = "all" | "named" | "attributes" | "combined";

const hasNamed = (v: AudienceInput) => (v.people?.length ?? 0) > 0 || (v.groups?.length ?? 0) > 0;
const hasAttributes = (v: AudienceInput) => !!(v.companyName?.trim() || v.department?.trim() || v.upnSuffix?.trim());

function derive(v: AudienceInput): Mode {
  if (hasNamed(v) && hasAttributes(v)) return "combined";
  if (hasNamed(v)) return "named";
  if (hasAttributes(v)) return "attributes";
  return "all";
}

/** Kratek opis občinstva za tabele ("skupina: Marketing · osebe: ana@…"); prazen niz = vsi. */
export function audienceSummary(v: AudienceInput, t: I18n["t"]): string {
  const parts: string[] = [];
  const groups = v.groups ?? [];
  const people = v.people ?? [];
  const list = (items: string[]) => items.slice(0, 3).join(", ") + (items.length > 3 ? t("audience.summary.more", { count: items.length - 3 }) : "");
  if (groups.length) parts.push(t("audience.summary.groups", { names: list(groups.map((g) => g.name || g.id)) }));
  if (people.length) parts.push(t("audience.summary.people", { names: list(people) }));
  return parts.join(" · ");
}

/**
 * Ena sama izbira občinstva: vsi, skupine in osebe ali atributi. Preklop načina pobriše polja drugih načinov,
 * zato nikoli ne ostanejo skriti pogoji, ki bi presenetili. Stari "kombinirani" zapisi se še vedno prikažejo celotni.
 */
export function AudienceFields({ value, onChange }: { value: AudienceInput; onChange: (patch: AudienceInput) => void }) {
  const { t } = useI18n();
  const [picked, setPicked] = useState<Mode | null>(null);
  const mode = picked ?? derive(value);

  const choose = (next: Mode) => {
    setPicked(next);
    if (next === "all") onChange({ companyName: null, department: null, upnSuffix: null, people: [], groups: [] });
    if (next === "named") onChange({ companyName: null, department: null, upnSuffix: null });
    if (next === "attributes") onChange({ people: [], groups: [] });
  };

  const showNamed = mode === "named" || mode === "combined";
  const showAttributes = mode === "attributes" || mode === "combined";

  return (
    <div className="stack" style={{ gap: 8 }}>
      <Caption1 className="muted">
        <b>{t("audience.title")}</b>
      </Caption1>
      <TabList size="small" selectedValue={mode} onTabSelect={(_, d) => choose(d.value as Mode)}>
        <Tab value="all">{t("audience.mode.all")}</Tab>
        <Tab value="named">{t("audience.mode.named")}</Tab>
        <Tab value="attributes">{t("audience.mode.attributes")}</Tab>
        {mode === "combined" && <Tab value="combined">{t("audience.mode.combined")}</Tab>}
      </TabList>

      {mode === "all" && <Caption1 className="muted">{t("audience.all.hint")}</Caption1>}

      {showNamed && <NamedAudience value={value} onChange={onChange} />}

      {showAttributes && (
        <div className="stack" style={{ gap: 8 }}>
          <Caption1 className="muted">{t("audience.attributes.hint")}</Caption1>
          <div className="row">
            <Field label={t("audience.field.company")} style={{ flex: 1 }}>
              <Input value={value.companyName ?? ""} onChange={(_, d) => onChange({ companyName: d.value })} />
            </Field>
            <Field label={t("audience.field.department")} style={{ flex: 1 }}>
              <Input value={value.department ?? ""} onChange={(_, d) => onChange({ department: d.value })} />
            </Field>
          </div>
          <Field label={t("audience.field.upnSuffix")} hint={t("audience.field.upnSuffixHint")}>
            <Input value={value.upnSuffix ?? ""} onChange={(_, d) => onChange({ upnSuffix: d.value })} />
          </Field>
        </div>
      )}
    </div>
  );
}

function NamedAudience({ value, onChange }: { value: AudienceInput; onChange: (patch: AudienceInput) => void }) {
  const { t } = useI18n();
  const groups = value.groups ?? [];
  const people = value.people ?? [];
  const [person, setPerson] = useState("");

  const addPerson = () => {
    const upn = person.trim().toLowerCase();
    if (!upn.includes("@")) return;
    if (!people.includes(upn)) onChange({ people: [...people, upn] });
    setPerson("");
  };

  return (
    <div className="stack" style={{ gap: 10 }}>
      <Caption1 className="muted">{t("audience.named.hint")}</Caption1>

      <GroupPicker selected={groups} onAdd={(g) => onChange({ groups: [...groups, g] })} />
      {groups.length > 0 && (
        <TagGroup onDismiss={(_, d) => onChange({ groups: groups.filter((g) => g.id !== d.value) })} aria-label={t("audience.groups")}>
          {groups.map((g) => (
            <Tag key={g.id} value={g.id} dismissible dismissIcon={{ "aria-label": t("audience.remove", { name: g.name || g.id }) }}>
              {g.name || g.id}
            </Tag>
          ))}
        </TagGroup>
      )}

      <div className="row" style={{ alignItems: "flex-end" }}>
        <div style={{ flex: 1 }}>
          <PersonPicker label={t("audience.people")} placeholder={t("audience.people.placeholder")} value={person} onChange={(upn) => setPerson(upn)} />
        </div>
        <Button onClick={addPerson} disabled={!person.includes("@")}>
          {t("audience.add")}
        </Button>
      </div>
      {people.length > 0 && (
        <TagGroup onDismiss={(_, d) => onChange({ people: people.filter((p) => p !== d.value) })} aria-label={t("audience.people")}>
          {people.map((p) => (
            <Tag key={p} value={p} dismissible dismissIcon={{ "aria-label": t("audience.remove", { name: p }) }}>
              {p}
            </Tag>
          ))}
        </TagGroup>
      )}
      {groups.length > 0 && <Caption1 className="muted">{t("audience.groups.pendingHint")}</Caption1>}
    </div>
  );
}

function GroupPicker({ selected, onAdd }: { selected: AudienceGroup[]; onAdd: (group: AudienceGroup) => void }) {
  const { api } = usePortal();
  const { t } = useI18n();
  const [query, setQuery] = useState("");
  const [options, setOptions] = useState<AudienceGroup[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState(false);

  useEffect(() => {
    const handle = setTimeout(() => {
      api
        .directoryGroups(query, 20)
        .then((r) => {
          setOptions(r.groups);
          setError(r.error);
        })
        .catch(() => setOptions([]));
    }, 200);
    return () => clearTimeout(handle);
  }, [api, query]);

  const available = options.filter((g) => !selected.some((s) => s.id === g.id));

  return (
    <div className="stack" style={{ gap: 6 }}>
      <Field label={t("audience.groups")}>
        <Combobox
          placeholder={t("audience.groups.placeholder")}
          value={query}
          selectedOptions={[]}
          open={open}
          onOpenChange={(_, d) => setOpen(d.open)}
          onChange={(e) => {
            setQuery(e.target.value);
            setOpen(true);
          }}
          onOptionSelect={(_, d) => {
            const group = available.find((g) => g.id === d.optionValue);
            if (group) onAdd(group);
            setQuery("");
            setOpen(false);
          }}
        >
          {available.map((g) => (
            <Option key={g.id} value={g.id} text={g.name}>
              {g.name}
            </Option>
          ))}
          {available.length === 0 && (
            <Option key="none" value="" disabled text="">
              {t("audience.groups.none")}
            </Option>
          )}
        </Combobox>
      </Field>
      {error && (
        <MessageBar intent="warning">
          <MessageBarBody>{t("audience.groups.error", { error })}</MessageBarBody>
        </MessageBar>
      )}
    </div>
  );
}
