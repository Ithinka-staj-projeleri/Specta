import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TemplateDraft } from '../../agents/models/template-draft';
import { EDDX_ACCEPT, EddxPage } from '../models/project-template';
import { ProjectTemplateService } from '../project-template.service';

/**
 * "Akış şemasından aktar" in the project template editor: an Edraw diagram (.eddx) is read, the person picks the page
 * (flow) and its steps, order and decisions fill the editor. Milestones come from the AI service when the company allows
 * it; it works without AI too. Nothing is saved here. Contract: docs/work-items.md → "Akış şemasından şablon (.eddx)".
 */
@Component({
    selector: 'app-template-import',
    imports: [FormsModule],
    templateUrl: './template-import.component.html',
    styleUrl: './template-import.component.scss',
})
export class TemplateImportComponent {
    private readonly templates = inject(ProjectTemplateService);

    /** The editor already has milestones or work items: the draft replaces them. */
    readonly hasContent = input(false);
    readonly drafted = output<TemplateDraft>();

    protected readonly accept = EDDX_ACCEPT;
    protected readonly file = signal<File | null>(null);
    protected readonly pages = signal<EddxPage[]>([]);
    protected readonly page = signal<number | null>(null);
    protected readonly reading = signal(false);
    protected readonly busy = signal(false);
    protected readonly result = signal<TemplateDraft | null>(null);

    /** Only pages with a flow, in the file's order (the one the person knows). */
    protected readonly flowPages = computed(() => this.pages().filter(p => p.stepCount > 0));
    protected readonly otherPages = computed(() => this.pages().length - this.flowPages().length);

    protected pick(input: HTMLInputElement): void {
        const file = input.files?.[0];
        input.value = '';
        if (!file || this.reading()) {
            return;
        }

        this.reading.set(true);
        this.result.set(null);
        this.templates.eddxPages(file).subscribe({
            next: pages => {
                this.reading.set(false);
                this.file.set(file);
                this.pages.set(pages);
                this.page.set(pages.find(p => p.stepCount > 0)?.number ?? null);
            },
            // The error interceptor shows the API's message (not an .eddx, unreadable file...).
            error: () => this.reading.set(false),
        });
    }

    protected importPage(): void {
        const file = this.file();
        const page = this.page();
        if (!file || page === null || this.busy()) {
            return;
        }

        this.busy.set(true);
        this.templates.eddxDraft(file, page).subscribe({
            next: draft => {
                this.busy.set(false);
                this.result.set(draft);
                this.drafted.emit(draft);
            },
            error: () => this.busy.set(false),
        });
    }
}
