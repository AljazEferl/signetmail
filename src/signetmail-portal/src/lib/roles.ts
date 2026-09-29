import type { Organization, PortalRole, TemplateStatus } from "./types";

const order: Record<PortalRole, number> = { None: 0, Viewer: 1, Editor: 2, Admin: 3, Owner: 4 };

/** Ali vloga dosega zahtevano raven (npr. atLeast("Admin", "Editor") === true). */
export function atLeast(role: PortalRole | undefined, required: PortalRole): boolean {
  return order[role ?? "None"] >= order[required];
}

export const roleLabels: Record<PortalRole, string> = {
  None: "Brez vloge",
  Viewer: "Bralec",
  Editor: "Urednik",
  Admin: "Admin",
  Owner: "Lastnik",
};

export const roleDescriptions: Record<Exclude<PortalRole, "None">, string> = {
  Viewer: "Ogled podpisov, pravil in predogledov",
  Editor: "Urejanje osnutkov in pošiljanje v pregled",
  Admin: "Objava, pravila, dostopi in podatki organizacije (tudi podrejenih)",
  Owner: "Vse, v vseh organizacijah",
};

export const statusLabels: Record<TemplateStatus, string> = {
  Draft: "Osnutek",
  Live: "Objavljen",
  Disabled: "Izklopljen",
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

/** Slug iz imena: "Primer d.o.o." → "dravske-elektrarne-maribor". */
export function slugify(value: string): string {
  return value
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 63);
}

export function formatDate(iso: string): string {
  const date = new Date(iso.endsWith("Z") || iso.includes("+") ? iso : `${iso}Z`);
  return date.toLocaleString("sl-SI", { dateStyle: "short", timeStyle: "short" });
}
