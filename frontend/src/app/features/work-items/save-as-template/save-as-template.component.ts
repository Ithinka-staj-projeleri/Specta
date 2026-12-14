import { Component, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { ProjectTemplate } from '../models/project-template';
import { ProjectTemplateService } from '../project-template.service';
import { ToastService } from '../../../shared/services/toast.service';

/**
 * "Şablon olarak kaydet" on the Görevler tab (company administrator): a new template from the project's active
 * milestones and its work items that are not canceled. Assignees, due dates and statuses stay with the project.
 */
@Component({
    selector: 'app-save-as-template',
    imports: [FormsModule],
    template: `
        <!-- Closes only with "Vazgeç", so a stray click outside does not lose what was typed. -->
        <div class="overlay">
            <form class="dialog" (ngSubmit)="save()" novalidate>
                <h3>Şablon olarak kaydet</h3>
                <p class="hint">
                    Projenin aktif aşamaları ve iptal edilmemiş görevleri; öncelik, "Onay gerekir", etiketler ve bekleme
                    bağlantılarıyla. Sorumlu, termin ve durum alınmaz.
                </p>
                <label class="field" [class.invalid]="errorFor('name')">
                    Şablon adı
                    <input name="name" [(ngModel)]="name" maxlength="200" />
                    @if (errorFor('name'); as error) { <span class="error">{{ error }}</span> }
                </label>
                <label class="field">
                    Açıklama
                    <input name="description" [(ngModel)]="description" maxlength="2000" />
                </label>
                <div class="actions">
                    <button type="button" class="button" (click)="cancelled.emit()">Vazgeç</button>
                    <button type="submit" class="button primary" [disabled]="saving()">{{ saving() ? 'Kaydediliyor…' : 'Kaydet' }}</button>
                </div>
            </form>
        </div>
    `,
    styles: `
        .overlay { position: fixed; inset: 0; z-index: 100; display: flex; align-items: flex-start; justify-content: center;
            padding: 48px 16px; background: var(--overlay); }
        .dialog { display: flex; flex-direction: column; gap: 12px; width: 100%; max-width: 480px; padding: 20px 24px;
            border-radius: var(--r); background: var(--panel); }
        h3 { margin: 0; }
        .hint { margin: 0; color: var(--muted); font-size: 13px; }
        .field { display: flex; flex-direction: column; gap: 4px; color: var(--muted); font-size: 13px; }
        input { padding: 7px 10px; border: 1px solid var(--line); border-radius: 6px; font: inherit; color: var(--fg); }
        .invalid input { border-color: var(--bad); }
        .error { color: var(--bad); }
        .actions { display: flex; justify-content: flex-end; gap: 8px; }
        .button { padding: 6px 14px; border: 1px solid var(--line); border-radius: 6px; background: var(--panel);
            color: var(--fg); font: inherit; cursor: pointer; }
        .button.primary { border-color: var(--accent); background: var(--accent); color: var(--on-solid); }
        .button:disabled { opacity: .5; cursor: not-allowed; }
    `,
})
export class SaveAsTemplateComponent {
    private readonly toast = inject(ToastService);
    private readonly service = inject(ProjectTemplateService);

    readonly projectId = input.required<number>();
    readonly saved = output<ProjectTemplate>();
    readonly cancelled = output<void>();

    protected name = '';
    protected description = '';
    protected readonly saving = signal(false);
    protected readonly errors = signal<Record<string, string[]>>({});

    protected errorFor(field: string): string | null {
        return this.errors()[field]?.[0] ?? null;
    }

    protected save(): void {
        if (!this.name.trim()) {
            this.errors.set({ name: ['Şablon adı zorunludur.'] });
            return;
        }
        this.saving.set(true);
        // A taken name (409) comes as a message from the error interceptor.
        this.service.fromProject(this.projectId(), this.name.trim(), this.description.trim() || null).subscribe({
            next: template => {
                this.saving.set(false);
                this.toast.success('Şablon kaydedildi.');
                this.saved.emit(template);
            },
            error: err => {
                this.saving.set(false);
                this.errors.set(fieldErrorsOf(err));
            },
        });
    }
}
