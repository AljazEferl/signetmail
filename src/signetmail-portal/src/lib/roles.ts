import type { MessageKey } from "../i18n";
import type { Organization, PortalRole, TemplateStatus } from "./types";

const order: Record<PortalRole, number> = { None: 0, Viewer: 1, Editor: 2, Admin: 3, Owner: 4 };

/** Ali vloga dosega zahtevano raven (npr. atLeast("Admin", "Editor") === true). */
export function atLeast(role: PortalRole | undefined, required: PortalRole): boolean {
  return order[role ?? "None"] >= order[required];
}

export const roleLabelKeys: Record<PortalRole, MessageKey> = {
  None: "role.None",
  Viewer: "role.Viewer",
  Editor: "role.Editor",
  Admin: "role.Admin",
  Owner: "role.Owner",
};

export const roleDescriptionKeys: Record<Exclude<PortalRole, "None">, MessageKey> = {
  Viewer: "role.desc.Viewer",
  Editor: "role.desc.Editor",
  Admin: "role.desc.Admin",
  Owner: "role.desc.Owner",
};

export const statusLabelKeys: Record<TemplateStatus, MessageKey> = {
  Draft: "status.Draft",
  Live: "status.Live",
  Disabled: "status.Disabled",
};

export interface OrganizationNode extends Organization {
  children: OrganizationNode[];
  depth: number;
}

/** Iz ploskega seznama zgradi drevo; organizacije brez vidnega starša postanejo korenske. */
export function buildTree(organizations: Organization[]): OrganizationNode[] {
  const byId = new Map<string, OrganizationNode>();
  for (const org of organizations) {
    byId.set(org.id, { ...org, children: [], depth: 0 });
  }

  const roots: OrganizationNode[] = [];
  for (const node of byId.values()) {
    const parent = node.parentId ? byId.get(node.parentId) : undefined;
    if (parent) {
      parent.children.push(node);
    } else {
      roots.push(node);
    }
  }

  const sort = (nodes: OrganizationNode[], depth: number) => {
    nodes.sort((a, b) => a.name.localeCompare(b.name, "sl"));
    for (const node of nodes) {
      node.depth = depth;
      sort(node.children, depth + 1);
    }
  };
  sort(roots, 0);
  return roots;
}

/** Drevo v vrstnem redu prikaza (globinsko), za sezname in izbirnike. */
export function flattenTree(nodes: OrganizationNode[]): OrganizationNode[] {
  return nodes.flatMap((node) => [node, ...flattenTree(node.children)]);
}

/** Organizacija in njeni predniki (od nje navzgor). */
export function ancestors(organizations: Organization[], id: string): Organization[] {
  const byId = new Map(organizations.map((o) => [o.id, o]));
  const result: Organization[] = [];
  const seen = new Set<string>();
  let current = byId.get(id);
  while (current && !seen.has(current.id)) {
    result.push(current);
    seen.add(current.id);
    current = current.parentId ? byId.get(current.parentId) : undefined;
  }

  return result;
}

/** Slug iz imena: "Primer storitve Maribor" → "primer-storitve-maribor". */
export function slugify(value: string): string {
  return value
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 63);
}
