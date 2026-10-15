import { Body1, Caption1, Field, Input, MessageBar, MessageBarBody, Select, Spinner } from "@fluentui/react-components";
import { SearchRegular } from "@fluentui/react-icons";
import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useI18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";
import type { UserFilter } from "../lib/types";

const LIMIT = 500;

/** Osebe iz imenika: kateri podpis dobijo in kdaj so ga nazadnje dobile prek add-ina ali agenta. */
export function UsersPage() {
  const { t, formatDateTime } = useI18n();
  const { api } = usePortal();
  const [params, setParams] = useSearchParams();
  const filter = (params.get("filter") ?? "") as UserFilter;
  const [search, setSearch] = useState(params.get("q") ?? "");
  const [query, setQuery] = useState(search);

  // Iskanje z rahlim zamikom, da ne kličemo API-ja ob vsaki črki.
  useEffect(() => {
    const id = setTimeout(() => setQuery(search.trim()), 300);
    return () => clearTimeout(id);
  }, [search]);

  const users = useLoad(() => api.users(query, filter), [query, filter]);
  const when = (iso: string | null, version: string | null) =>
    iso ? (
      <>
        {formatDateTime(iso)}
        {version && <Caption1 className="muted"> · {version}</Caption1>}
      </>
    ) : (
      <span className="muted">{t("users.never")}</span>
    );

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("users.title")}</h1>
          <Caption1 className="muted">{t("users.subtitle")}</Caption1>
        </div>
      </div>

      <div className="row" style={{ gap: 16, marginBottom: 16, alignItems: "flex-end", flexWrap: "wrap" }}>
        <Field label={t("users.search")} style={{ flex: "1 1 320px" }}>
          <Input contentBefore={<SearchRegular />} value={search} onChange={(_, d) => setSearch(d.value)} />
        </Field>
        <Field label={t("users.filter")} style={{ minWidth: 260 }}>
          <Select
            value={filter}
            onChange={(_, d) => {
              const next = new URLSearchParams(params);
              if (d.value) next.set("filter", d.value);
              else next.delete("filter");
              setParams(next, { replace: true });
            }}
          >
            <option value="">{t("users.filter.all")}</option>
            <option value="nosignature">{t("users.filter.nosignature")}</option>
            <option value="inactive">{t("users.filter.inactive")}</option>
          </Select>
        </Field>
      </div>

      {users.loading && <Spinner />}
      {users.error && (
        <MessageBar intent="error">
          <MessageBarBody>{users.error}</MessageBarBody>
        </MessageBar>
      )}
      {users.data?.length === 0 && <Body1 className="muted">{t("users.empty")}</Body1>}
      {users.data && users.data.length > 0 && (
        <div className="panel">
          <table className="simple">
            <thead>
              <tr>
                <th>{t("users.col.person")}</th>
                <th>{t("users.col.department")}</th>
                <th>{t("users.col.signature")}</th>
                <th style={{ width: 190 }}>{t("users.col.addin")}</th>
                <th style={{ width: 190 }}>{t("users.col.agent")}</th>
              </tr>
            </thead>
            <tbody>
              {users.data.map((u) => (
                <tr key={u.upn}>
                  <td>
                    <Link to={`/check?upn=${encodeURIComponent(u.upn)}`} title={t("users.check")}>
                      {u.displayName || u.upn}
                    </Link>
                    <br />
                    <Caption1 className="muted">{[u.jobTitle, u.upn].filter(Boolean).join(" · ")}</Caption1>
                  </td>
                  <td>{u.department}</td>
                  <td>{u.signature ?? <span className="muted">{t("users.none")}</span>}</td>
                  <td>{when(u.lastAddinUtc, u.addinVersion)}</td>
                  <td>{when(u.lastAgentUtc, u.agentVersion)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {users.data.length >= LIMIT && <Caption1 className="muted">{t("users.limited", { n: LIMIT })}</Caption1>}
        </div>
      )}
    </div>
  );
}
