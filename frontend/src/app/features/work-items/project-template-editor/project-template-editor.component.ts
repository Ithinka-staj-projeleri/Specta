import { Component, computed, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { TemplateDraft } from '../../agents/models/template-draft';
import { LabelService } from '../label.service';
import { labelTextColor } from '../models/label';
import {
    ProjectTemplateContent, TemplateWorkItem, moveWorkItem, nextKey, withoutMilestone, withoutWorkItem,
} from '../models/project-template';
import { WORK_ITEM_PRIORITIES, WORK_ITEM_PRIORITY_LABELS, WorkItemPriority } from '../models/work-item';
import { ProjectTemplateService } from '../project-template.service';
import { TemplateAssistantComponent } from '../template-assistant/template-assistant.component';
import { TemplateImportComponent } from '../template-import/template-import.component';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

/** One group of the editor: a milestone (key) or the items without one (null). */
interface Group {
    key: string | null;
    index: number;
    items: TemplateWorkItem[];
}

/**
 * /admin/project-templates/new and /admin/project-templates/:id (company administrator): a template's milestones and
 * work items, with priority, "Onay gerekir", labels and waiting links (karar 15b). Saved whole; the API checks it and
 * returns the problems by field. Contract: docs/work-items.md → ProjectTemplate
 */
@Component({
    selector: 'app-project-template-editor',
    imports: [SkeletonComponent, FormsModule, RouterLink, EmptyStateComponent, TemplateAssistantComponent, TemplateImportComponent],
    templateUrl: './project-template-editor.component.html',
    styleUrl: './project-template-editor.component.scss',
})
export class ProjectTemplateEditorComponent {
    private readonly service = inject(ProjectTemplateService);
    private readonly router = inject(Router);

    protected readonly priorities = WORK_ITEM_PRIORITIES;
    protected readonly priorityLabels = WORK_ITEM_PRIORITY_LABELS;
    protected readonly labelTextColor = labelTextColor;

    /** null for a new template. */
    protected readonly templateId = toSignal(
        inject(ActivatedRoute).paramMap.pipe(map(p => (p.get('id') === 'new' ? null : Number(p.get('id'))))),
        { requireSync: true });

    private readonly labelService = inject(LabelService);
    private readonly labels = rxResource({ stream: () => this.labelService.list() });

    protected name = '';
    protected description = '';
    protected isActive = true;
    protected readonly content = signal<ProjectTemplateContent>({ milestones: [], workItems: [], links: [] });

    protected readonly loading = signal(false);
    protected readonly loadFailed = signal(false);
    protected readonly saving = signal(false);
    protected readonly errors = signal<Record<string, string[]>>({});

    constructor() {
        const id = this.templateId();
        if (id !== null) {
            this.loading.set(true);
            this.service.get(id).subscribe({
                next: template => {
                    this.name = template.name;
                    this.description = template.description ?? '';
                    this.isActive = template.isActive;
                    this.content.set(template.content);
                    this.loading.set(false);
                },
                error: () => {
                    this.loading.set(false);
                    this.loadFailed.set(true);
                },
            });
        }
    }

    /** Active labels, and inactive ones already in the template (they stay; a new project skips them). */
    protected readonly labelOptions = computed(() => {
        const used = new Set(this.content().workItems.flatMap(w => w.labelIds));
        return (this.labels.hasValue() ? this.labels.value() : []).filter(l => l.isActive || used.has(l.id));
    });

    protected readonly groups = computed<Group[]>(() => {
        const c = this.content();
        const groups: Group[] = c.milestones.map((m, index) => ({
            key: m.key, index, items: c.workItems.filter(w => w.milestoneKey === m.key),
        }));
        groups.push({ key: null, index: -1, items: c.workItems.filter(w => w.milestoneKey === null) });
        return groups;
    });

    protected readonly hasContent = computed(() => this.content().milestones.length > 0 || this.content().workItems.length > 0);

    /** The assistant's draft replaces the content; the name and description are filled only when empty. Not saved yet. */
    protected applyDraft(draft: TemplateDraft): void {
        this.content.set(draft.content);
        if (!this.name.trim() && draft.name) this.name = draft.name;
        if (!this.description.trim() && draft.description) this.description = draft.description;
        this.errors.set({});
    }

    /** The API's problems as one list: the content's paths point into arrays, so they are shown by place and field. */
    protected readonly problems = computed(() =>
        Object.entries(this.errors())
            .filter(([path]) => path !== 'name' && path !== 'description')
            .map(([path, messages]) => `${this.describe(path)}: ${messages[0]}`));

    protected errorFor(field: 'name' | 'description'): string | null {
        return this.errors()[field]?.[0] ?? null;
    }

    protected titleOf(key: string): string {
        const items = this.content().workItems;
        const index = items.findIndex(w => w.key === key);
        return index === -1 ? key : `${index + 1}. ${items[index].title || 'Başlıksız görev'}`;
    }

    // --- Milestones ---

    protected addMilestone(): void {
        this.content.update(c => ({
            ...c,
            milestones: [...c.milestones, { key: nextKey('m', c.milestones.map(m => m.key)), name: '', description: null }],
        }));
    }

    protected renameMilestone(index: number, name: string): void {
        this.content.update(c => ({ ...c, milestones: c.milestones.map((m, i) => (i === index ? { ...m, name } : m)) }));
    }

    protected moveMilestone(index: number, step: -1 | 1): void {
        this.content.update(c => {
            const milestones = [...c.milestones];
            const other = index + step;
            if (other < 0 || other >= milestones.length) return c;
            [milestones[index], milestones[other]] = [milestones[other], milestones[index]];
            return { ...c, milestones };
        });
    }

    protected removeMilestone(key: string): void {
        this.content.update(c => withoutMilestone(c, key));
    }

    // --- Work items ---

    protected addItem(milestoneKey: string | null): void {
        this.content.update(c => ({
            ...c,
            workItems: [...c.workItems, {
                key: nextKey('w', c.workItems.map(w => w.key)), milestoneKey, title: '', description: null,
                priority: 'None', requiresApproval: false, labelIds: [],
            }],
        }));
    }

    protected updateItem(key: string, change: Partial<TemplateWorkItem>): void {
        this.content.update(c => ({ ...c, workItems: c.workItems.map(w => (w.key === key ? { ...w, ...change } : w)) }));
    }

    protected setPriority(key: string, priority: WorkItemPriority): void {
        this.updateItem(key, { priority });
    }

    protected toggleLabel(item: TemplateWorkItem, labelId: number): void {
        const labelIds = item.labelIds.includes(labelId) ? item.labelIds.filter(id => id !== labelId) : [...item.labelIds, labelId];
        this.updateItem(item.key, { labelIds });
    }

    protected moveItem(key: string, step: -1 | 1): void {
        this.content.update(c => moveWorkItem(c, key, step));
    }

    protected removeItem(key: string): void {
        this.content.update(c => withoutWorkItem(c, key));
    }

    // --- Waiting links ---

    protected waitsFor(key: string): string[] {
        return this.content().links.filter(l => l.workItemKey === key).map(l => l.waitsForKey);
    }

    /** Items this one could wait for; the API refuses a cycle with its reason. */
    protected linkOptions(key: string): TemplateWorkItem[] {
        const waited = new Set(this.waitsFor(key));
        return this.content().workItems.filter(w => w.key !== key && !waited.has(w.key));
    }

    protected addLink(workItemKey: string, waitsForKey: string): void {
        if (!waitsForKey) return;
        this.content.update(c => ({ ...c, links: [...c.links, { workItemKey, waitsForKey }] }));
    }

    protected removeLink(workItemKey: string, waitsForKey: string): void {
        this.content.update(c => ({
            ...c, links: c.links.filter(l => !(l.workItemKey === workItemKey && l.waitsForKey === waitsForKey)),
        }));
    }

    // --- Saving ---

    protected save(): void {
        const errors: Record<string, string[]> = {};
        if (!this.name.trim()) errors['name'] = ['Şablon adı zorunludur.'];
        this.errors.set(errors);
        if (Object.keys(errors).length > 0) return;

        const body = {
            name: this.name.trim(),
            description: this.description.trim() || null,
            content: this.content(),
            isActive: this.isActive,
        };
        const id = this.templateId();
        const request = id === null ? this.service.create(body) : this.service.update(id, body);

        this.saving.set(true);
        request.subscribe({
            next: () => {
                this.saving.set(false);
                this.router.navigate(['/admin/project-templates']);
            },
            error: err => {
                this.saving.set(false);
                this.errors.set(fieldErrorsOf(err));
            },
        });
    }

    /** "content.workItems[2].title" → "3. görev (Ekranlar çizilir) · title". */
    private describe(path: string): string {
        const match = /^content\.(milestones|workItems|links)\[(\d+)\]\.?(\w*)/.exec(path);
        if (!match) return 'Şablon';
        const index = Number(match[2]);
        const c = this.content();
        switch (match[1]) {
            case 'milestones':
                return `${index + 1}. aşama (${c.milestones[index]?.name || 'adsız'})`;
            case 'workItems':
                return `${index + 1}. görev (${c.workItems[index]?.title || 'başlıksız'})`;
            default: {
                const link = c.links[index];
                return link ? `Bağlantı: ${this.titleOf(link.workItemKey)} → ${this.titleOf(link.waitsForKey)}` : 'Bağlantı';
            }
        }
    }
}
