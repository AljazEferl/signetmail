import {
  Toast,
  ToastBody,
  ToastTitle,
  Toaster,
  useId,
  useToastController,
  type ToastIntent,
} from "@fluentui/react-components";
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { PortalApi } from "./api";
import { useI18n } from "../i18n";
import type { AuthClient } from "./auth";
import type { Me, Organization } from "./types";

interface PortalState {
  api: PortalApi;
  auth: AuthClient;
  me: Me;
  organizations: Organization[];
  reloadOrganizations: () => Promise<void>;
  notify: (title: string, intent?: ToastIntent, body?: string) => void;
  /** Prikaže napako iz klica API-ja kot obvestilo. */
  fail: (error: unknown) => void;
}

const Context = createContext<PortalState | null>(null);

export function usePortal(): PortalState {
  const value = useContext(Context);
  if (!value) throw new Error("usePortal zunaj PortalProvider");
  return value;
}

export function errorText(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

export function PortalProvider({ auth, me, children }: { auth: AuthClient; me: Me; children: ReactNode }) {
  const api = useMemo(() => new PortalApi(auth), [auth]);
  const [organizations, setOrganizations] = useState<Organization[]>([]);
  const { t } = useI18n();
  const toasterId = useId("toaster");
  const { dispatchToast } = useToastController(toasterId);

  const notify = useCallback(
    (title: string, intent: ToastIntent = "success", body?: string) =>
      dispatchToast(
        <Toast>
          <ToastTitle>{title}</ToastTitle>
          {body ? <ToastBody>{body}</ToastBody> : null}
        </Toast>,
        { intent, timeout: intent === "error" ? 8000 : 3000 },
      ),
    [dispatchToast],
  );

  const fail = useCallback((error: unknown) => notify(t("app.error"), "error", errorText(error)), [notify, t]);

  const reloadOrganizations = useCallback(async () => {
    try {
      setOrganizations(await api.organizations());
    } catch (error) {
      fail(error);
    }
  }, [api, fail]);

  useEffect(() => {
    void reloadOrganizations();
  }, [reloadOrganizations]);

  const value = useMemo(
    () => ({ api, auth, me, organizations, reloadOrganizations, notify, fail }),
    [api, auth, me, organizations, reloadOrganizations, notify, fail],
  );

  return (
    <Context.Provider value={value}>
      {children}
      <Toaster toasterId={toasterId} position="bottom-end" />
    </Context.Provider>
  );
}

/** Preprost nalagalnik: podatki, napaka, ponovno nalaganje. */
export function useLoad<T>(load: () => Promise<T>, deps: unknown[]): { data: T | undefined; error: string | null; loading: boolean; reload: () => void } {
  const [data, setData] = useState<T>();
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [tick, setTick] = useState(0);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    load()
      .then((value) => {
        if (!cancelled) {
          setData(value);
          setError(null);
        }
      })
      .catch((e: unknown) => {
        if (!cancelled) setError(errorText(e));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [...deps, tick]);

  return { data, error, loading, reload: () => setTick((t) => t + 1) };
}
