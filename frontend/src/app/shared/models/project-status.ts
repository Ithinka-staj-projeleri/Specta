import { Permission } from './permission';

/** ProjectStatus as the API sends it (enum as text). Faz 8: the request is a status (UnderReview), not a list. */
export type ProjectStatus =
    | 'UnderReview' | 'Planned' | 'Postponed' | 'Active' | 'Closed' | 'Rejected' | 'Lost' | 'Redirected';

export type ProjectStatusCategory = 'Waiting' | 'Planned' | 'Started' | 'Completed' | 'Canceled';

/** Every status in the order screens list them (by category). */
export const PROJECT_STATUSES: ProjectStatus[] =
    ['UnderReview', 'Planned', 'Postponed', 'Active', 'Closed', 'Rejected', 'Lost', 'Redirected'];

/** Turkish status names shown on screen (same as the backend's ProjectStatusNames). */
export const PROJECT_STATUS_LABELS: Record<ProjectStatus, string> = {
    UnderReview: 'Değerlendirmede',
    Planned: 'Planlandı',
    /** Put on hold with a postponement decision; takes no records until taken back. */
    Postponed: 'Ertelendi',
    Active: 'Devam Ediyor',
    Closed: 'Tamamlandı',
    Rejected: 'Reddedildi',
    Lost: 'Kaybedildi',
    Redirected: 'Yönlendirildi',
};

/** The same categories as the backend's ProjectStatusRules.CategoryOf. */
export const PROJECT_STATUS_CATEGORIES: Record<ProjectStatus, ProjectStatusCategory> = {
    UnderReview: 'Waiting',
    Planned: 'Planned',
    Postponed: 'Planned',
    Active: 'Started',
    Closed: 'Completed',
    Rejected: 'Canceled',
    Lost: 'Canceled',
    Redirected: 'Canceled',
};

/** Statuses whose project takes records (work items, risks…); the others are read only (docs/work-items.md → 3.5). */
export const OPEN_PROJECT_STATUSES: ProjectStatus[] = ['UnderReview', 'Planned', 'Active'];

export function takesRecords(status: ProjectStatus): boolean {
    return OPEN_PROJECT_STATUSES.includes(status);
}

/** Set only by the rejection / postponement decision (reject / postpone), never on the status menu. */
export function isDecisionStatus(status: ProjectStatus): boolean {
    return status === 'Rejected' || status === 'Postponed';
}

/**
 * The permission a move needs, as the backend's ProjectStatusRules.PermissionFor (karar 17b); null when anyone may.
 * The screen only uses it to disable a choice; the API decides.
 */
export function permissionForStatusChange(from: ProjectStatus, to: ProjectStatus): Permission | null {
    if (from === to) return null;
    if (isDecisionStatus(from) || isDecisionStatus(to)) return 'Approval';
    return from === 'Closed' || to === 'Closed' ? 'ProjectManagement' : null;
}
