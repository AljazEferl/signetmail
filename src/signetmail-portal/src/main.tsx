import { FluentProvider } from "@fluentui/react-components";
import { StrictMode, useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App";
import { LanguageProvider, translate, readStoredLang } from "./i18n";
import { loadConfig } from "./lib/api";
import { createAuthClient } from "./lib/auth";
import { darkTheme, lightTheme } from "./theme";
import "./styles.css";

function useSystemDarkMode(): boolean {
  const query = "(prefers-color-scheme: dark)";
  const [dark, setDark] = useState(() => window.matchMedia?.(query).matches ?? false);
  useEffect(() => {
    const media = window.matchMedia?.(query);
    if (!media) return;
    const onChange = (e: MediaQueryListEvent) => setDark(e.matches);
    media.addEventListener("change", onChange);
    return () => media.removeEventListener("change", onChange);
  }, []);
  return dark;
}

function Root({ children }: { children: React.ReactNode }) {
  const dark = useSystemDarkMode();
  return (
    // Razreda ne dajemo na FluentProvider: Fluent ga prenese tudi na portale (spustni seznami, namigi),
    // ki bi z height: 100% in ozadjem prekrili celo stran.
    <FluentProvider theme={dark ? darkTheme : lightTheme} style={{ height: "100%" }}>
      <div className="app-root">{children}</div>
    </FluentProvider>
  );
}

async function start() {
  const root = createRoot(document.getElementById("root")!);
  try {
    const config = await loadConfig();
    const auth = await createAuthClient(config);
    root.render(
      <StrictMode>
        <LanguageProvider>
          <Root>
            <App auth={auth} />
          </Root>
        </LanguageProvider>
      </StrictMode>,
    );
  } catch (error) {
    root.render(
      <Root>
        <div className="fatal">
          <h1>SignetMail</h1>
          <p>{translate(readStoredLang(), "app.fatal", { error: error instanceof Error ? error.message : String(error) })}</p>
        </div>
      </Root>,
    );
  }
}

void start();
