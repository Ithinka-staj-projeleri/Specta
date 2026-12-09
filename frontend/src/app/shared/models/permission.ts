/**
 * Yetki: a fixed, short list, the same in every company; a user can have any number of them, or none. Faz 8 · B9 kept three
 * (Talep Açma, Proje Yönetimi, Onay); everything else in a project is open to every user. Contract: docs/work-items.md →
 * Kim ne yapabilir. The names are the backend's PermissionNames. There are no roles
 * or ready-made sets: each permission is ticked on its own.
 */
export type Permission = 'Analysis' | 'ProjectManagement' | 'Approval';

/** In the backend enum's order, which is also the order lists show. */
export const PERMISSIONS: readonly Permission[] = ['Analysis', 'ProjectManagement', 'Approval'];

export const PERMISSION_LABELS: Record<Permission, string> = {
    Analysis: 'Talep Açma',
    ProjectManagement: 'Proje Yönetimi',
    Approval: 'Onay',
};

/** GET /api/v1/permissions: the list with the names the screen shows. */
export interface PermissionCatalog {
    permissions: { value: Permission; name: string }[];
}

/** "Talep Açma, Onay" in the list's order; `empty` when there are none. */
export function permissionNames(permissions: readonly Permission[] | null | undefined, empty = 'Yetki yok'): string {
    const names = PERMISSIONS.filter(p => permissions?.includes(p)).map(p => PERMISSION_LABELS[p]);
    return names.length ? names.join(', ') : empty;
}

/** "Şirket yöneticinizden isteyin: Deniz Aydın, Mert Kaya." — the backend's PermissionMessages.AskAdmins. */
export function askAdmins(admins: readonly string[]): string {
    return admins.length ? `Şirket yöneticinizden isteyin: ${admins.join(', ')}.` : 'Şirket yöneticinizden isteyin.';
}

/** Shown in place of the request form to someone without "Talep Açma" (karar 2b; same text as the 403). */
export function newRequestBlockedMessage(admins: readonly string[]): string {
    return `Talep açmak için «${PERMISSION_LABELS.Analysis}» yetkisi gerekir. ${askAdmins(admins)}`;
}

/**
 * A refusal split so the permission's name can be emphasised: "Bu adım için «Test» yetkisi gerekir…" →
 * ["Bu adım için ", "Test", " yetkisi gerekir…"]. A text without «…» is one part.
 */
export function splitPermissionName(text: string): { before: string; name: string | null; after: string } {
    const match = /«([^»]+)»/.exec(text);
    return match
        ? { before: text.slice(0, match.index), name: match[1], after: text.slice(match.index + match[0].length) }
        : { before: text, name: null, after: '' };
}
