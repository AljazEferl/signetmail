/**
 * Nastavitve in prijava za HTML runtime (novi Outlook, Outlook na spletu, Mac):
 * config.json poleg strani + žeton prek Nested App Auth.
 */

import { config as buildConfig } from "../config";
import { getApiToken } from "./naa";
import type { SignatureContext } from "./office";
import { loadRuntimeConfig } from "./runtimeConfig";

let context: Promise<SignatureContext> | undefined;

export function getSignatureContext(interactive: boolean): Promise<SignatureContext> {
  context ??= loadRuntimeConfig((input, init) => fetch(input, init), "config.json", buildConfig).then((config) => ({
    config,
  }));

  return context.then((c) => ({
    ...c,
    getToken: c.config.auth ? () => getApiToken(c.config.auth, interactive) : undefined,
  }));
}
