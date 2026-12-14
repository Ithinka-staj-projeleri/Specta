import { WorkItemPriority } from './work-item';

/** A row of GET /api/v1/project-templates. Contract: docs/work-items.md → 4.6 */
export interface ProjectTemplateListItem {
    id: number;
    name: string;
    description: string | null;
    isActive: boolean;
    milestoneCount: number;
    workItemCount: number;
}

export interface TemplateMilestone {
    key: string;
    name: string;
    description: string | null;
}

export interface TemplateWorkItem {
    key: string;
    /** null: the item has no milestone. */
    milestoneKey: string | null;
    title: string;
    description: string | null;
    priority: WorkItemPriority;
    requiresApproval: boolean;
    labelIds: number[];
}

/** The item with workItemKey waits for the one with waitsForKey. */
export interface TemplateLink {
    workItemKey: string;
    waitsForKey: string;
}

/** Keys are valid only inside the template; the order is the order of the lists. */
export interface ProjectTemplateContent {
    milestones: TemplateMilestone[];
    workItems: TemplateWorkItem[];
    links: TemplateLink[];
}

export interface ProjectTemplate {
    id: number;
    name: string;
    description: string | null;
    isActive: boolean;
    content: ProjectTemplateContent;
}

export interface SaveProjectTemplate {
    name: string;
    description: string | null;
    content: ProjectTemplateContent;
    /** Read only when editing; a new template is active. */
    isActive: boolean;
}

/** The first key not used yet: "m1", "m2"... for milestones, "w1"... for work items. */
export function nextKey(prefix: 'm' | 'w', used: readonly string[]): string {
    const taken = new Set(used);
    let n = used.length + 1;
    while (taken.has(`${prefix}${n}`)) n++;
    return `${prefix}${n}`;
}

/**
 * The content without an item: its links go too, so the template stays valid. Items of a removed milestone stay,
 * without a milestone.
 */
export function withoutWorkItem(content: ProjectTemplateContent, key: string): ProjectTemplateContent {
    return {
        ...content,
        workItems: content.workItems.filter(w => w.key !== key),
        links: content.links.filter(l => l.workItemKey !== key && l.waitsForKey !== key),
    };
}

export function withoutMilestone(content: ProjectTemplateContent, key: string): ProjectTemplateContent {
    return {
        ...content,
        milestones: content.milestones.filter(m => m.key !== key),
        workItems: content.workItems.map(w => (w.milestoneKey === key ? { ...w, milestoneKey: null } : w)),
    };
}

/**
 * Moves an item one place up or down among the items of its own milestone; the list keeps its other order.
 * Returns the content unchanged when there is no neighbour that way.
 */
export function moveWorkItem(content: ProjectTemplateContent, key: string, step: -1 | 1): ProjectTemplateContent {
    const items = [...content.workItems];
    const index = items.findIndex(w => w.key === key);
    if (index === -1) return content;
    const group = items[index].milestoneKey;
    let other = index + step;
    while (other >= 0 && other < items.length && items[other].milestoneKey !== group) other += step;
    if (other < 0 || other >= items.length) return content;
    [items[index], items[other]] = [items[other], items[index]];
    return { ...content, workItems: items };
}

/** A page of an uploaded .eddx diagram; stepCount 0 for a cover or list page (POST /project-templates/eddx/pages). */
export interface EddxPage {
    number: number;
    name: string;
    stepCount: number;
}

/** Edraw flow diagrams the template editor can import. */
export const EDDX_ACCEPT = '.eddx';
