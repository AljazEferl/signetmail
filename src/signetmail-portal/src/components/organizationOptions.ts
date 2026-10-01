import { usePortal } from "../lib/context";
import { atLeast, buildTree, flattenTree } from "../lib/roles";

/** Organizacije, v katerih ima prijavljena oseba vsaj vlogo Editor (v vrstnem redu drevesa, z globino za zamik). */
export function useEditableOrganizations() {
  const { organizations } = usePortal();
  return flattenTree(buildTree(organizations)).filter((o) => atLeast(o.role, "Editor"));
}
