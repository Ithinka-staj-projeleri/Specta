import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { Router } from '@angular/router';
import { CopyLinkButtonComponent } from '../../../shared/components/copy-link-button/copy-link-button.component';
import { recordLinkFrom } from '../../../shared/models/record-link';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, of } from 'rxjs';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { LookupService } from '../../../shared/services/lookup.service';
import { AuthService } from '../../../core/auth/auth.service';
import {
    RISK_SEVERITY_LABELS, RISK_SEVERITY_TONES, RISK_STATUS_LABELS, Risk, RiskStatus, SaveRisk, severityOf,
} from '../models/risk';
import { RiskCategoryService } from '../risk-category.service';
import { RiskService } from '../risk.service';
import { AgentService } from '../../agents/agent.service';
import { RiskAssessmentSuggestion, SuggestedRisk } from '../../agents/models/risk-suggestions';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';
import { ToastService } from '../../../shared/services/toast.service';

type Field = 'title' | 'description' | 'categoryId' | 'probability' | 'impact' | 'mitigation' | 'ownerUserId' | 'status';

/** Add or edit a risk. The status can be changed only when editing; a new risk starts as Open. */
@Component({
    selector: 'app-risk-form',
    imports: [SkeletonComponent, ReactiveFormsModule, StatusBadgeComponent, CopyLinkButtonComponent],
    templateUrl: './risk-form.component.html',
    styleUrl: './risk-form.component.scss',
})
export class RiskFormComponent implements OnInit {
    private readonly toast = inject(ToastService);
    private readonly riskService = inject(RiskService);
    private readonly agentService = inject(AgentService);
    private readonly fb = inject(FormBuilder);

    readonly projectId = input.required<number>();
    /** null adds a new risk. */
    readonly riskId = input<number | null>(null);

    private readonly router = inject(Router);

    /** "Bağlantıyı kopyala" (Faz 5 · F8): only for a saved record. */
    protected readonly link = computed(() => {
        const id = this.riskId();
        return id === null ? null : recordLinkFrom(this.router.url, this.projectId(), 'risks', id);
    });
    /** A new risk filled from the AI assistant's suggestion; the person checks it and saves. */
    readonly suggestion = input<SuggestedRisk | null>(null);

    readonly saved = output<Risk>();
    readonly cancelled = output<void>();

    protected readonly statusLabels = RISK_STATUS_LABELS;
    protected readonly severityLabels = RISK_SEVERITY_LABELS;
    protected readonly severityTones = RISK_SEVERITY_TONES;
    private readonly _categoryService = inject(RiskCategoryService);
    private readonly _allCategories = rxResource({ stream: () => this._categoryService.list() });
    /** The risk's saved category, kept in the list even if it was made inactive later. */
    private readonly _savedCategoryId = signal<number | null>(null);
    /** The company's active categories, plus the risk's own category if it was made inactive later. */
    protected readonly categories = computed(() =>
        (this._allCategories.value() ?? []).filter(c => c.isActive || c.id === this._savedCategoryId()));
    protected readonly statuses = Object.keys(RISK_STATUS_LABELS) as RiskStatus[];
    protected readonly levels = [1, 2, 3, 4, 5];
    // A failed load leaves the list empty; the error interceptor has already told the user.
    protected readonly users = toSignal(inject(LookupService).users$.pipe(catchError(() => of([]))), { initialValue: [] });

    // A new risk starts without a category, 3 × 3, owned by the person adding it.
    protected readonly form = this.fb.nonNullable.group({
        title: ['', [Validators.required, Validators.maxLength(300)]],
        description: ['', Validators.maxLength(2000)],
        categoryId: this.fb.control<number | null>(null),
        probability: this.fb.nonNullable.control(3),
        impact: this.fb.nonNullable.control(3),
        mitigation: ['', Validators.maxLength(2000)],
        ownerUserId: this.fb.control<number | null>(inject(AuthService).user()?.id ?? null),
        status: this.fb.nonNullable.control<RiskStatus>('Open'),
    });

    private readonly levelsValue = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

    /** Score and severity while choosing, so the person sees where the risk lands on the heat map. */
    protected readonly score = computed(() => {
        const value = this.levelsValue();
        return Number(value.probability ?? 3) * Number(value.impact ?? 3);
    });
    protected readonly severity = computed(() => severityOf(this.score()));

    /** The risk's code while editing ("RSK-003"). */
    protected readonly code = signal<string | null>(null);
    protected readonly loading = signal(false);
    protected readonly saving = signal(false);
    protected readonly submitted = signal(false);
    /** Messages from the API, by field name. */
    protected readonly serverErrors = signal<Record<string, string[]>>({});

    /** "Puan ve aksiyon öner" is shown only when the AI service is on and the risk can be changed. */
    protected readonly assistantEnabled = toSignal(this.agentService.riskAssistantEnabled(), { initialValue: false });
    protected readonly assessing = signal(false);
    /** The last score suggestion, with its reason; the suggested values are already in the form. */
    protected readonly assessment = signal<RiskAssessmentSuggestion | null>(null);
    /** A suggested preventive action not written into the form because the person had already typed one. */
    protected readonly otherMitigation = signal<string | null>(null);

    ngOnInit(): void {
        const id = this.riskId();
        if (id === null) {
            this.fillFrom(this.suggestion());
            return;
        }

        this.loading.set(true);
        this.riskService.get(this.projectId(), id).subscribe({
            next: risk => {
                this.code.set(risk.code);
                this._savedCategoryId.set(risk.categoryId);
                this.form.setValue({
                    title: risk.title,
                    description: risk.description ?? '',
                    categoryId: risk.categoryId,
                    probability: risk.probability,
                    impact: risk.impact,
                    mitigation: risk.mitigation ?? '',
                    ownerUserId: risk.owner.id,
                    status: risk.status,
                });
                this.loading.set(false);
            },
            error: () => this.cancelled.emit(),
        });
    }

    /** Asks the AI service for probability, impact and a preventive action for the risk as typed so far. */
    protected suggestAssessment(): void {
        const value = this.form.getRawValue();
        const title = value.title.trim();
        if (!title || this.assessing()) {
            return;
        }

        this.assessing.set(true);
        this.agentService.suggestRiskAssessment(this.projectId(), title, value.description.trim() || null).subscribe({
            next: suggestion => {
                this.assessing.set(false);
                this.assessment.set(suggestion);
                if (suggestion.probability !== null && suggestion.impact !== null) {
                    this.form.patchValue({ probability: suggestion.probability, impact: suggestion.impact });
                }
                // Never overwrite what the person wrote; offer the suggestion next to it instead.
                const mitigation = suggestion.mitigation;
                if (mitigation && !this.form.controls.mitigation.value.trim()) {
                    this.form.patchValue({ mitigation });
                    this.otherMitigation.set(null);
                } else {
                    this.otherMitigation.set(mitigation);
                }
            },
            // The error interceptor shows the API's message (service busy, quota...).
            error: () => this.assessing.set(false),
        });
    }

    protected useOtherMitigation(): void {
        const mitigation = this.otherMitigation();
        if (mitigation) {
            this.form.patchValue({ mitigation });
            this.otherMitigation.set(null);
        }
    }

    private fillFrom(suggestion: SuggestedRisk | null): void {
        if (!suggestion) {
            return;
        }

        this.form.patchValue({
            title: suggestion.title,
            description: suggestion.description ?? '',
            mitigation: suggestion.mitigation ?? '',
            ...(suggestion.categoryId !== null ? { categoryId: suggestion.categoryId } : {}),
            ...(suggestion.probability !== null && suggestion.impact !== null
                ? { probability: suggestion.probability, impact: suggestion.impact }
                : {}),
        });
    }

    /** The first message for a field: the API's first, then the form's own check after the first save. */
    protected errorFor(field: Field): string | null {
        const fromServer = this.serverErrors()[field];
        if (fromServer?.length) {
            return fromServer[0];
        }

        if (!this.submitted()) {
            return null;
        }

        const value = this.form.getRawValue();
        switch (field) {
            case 'title':
                if (!value.title.trim()) return 'Risk tanımı zorunludur.';
                if (value.title.length > 300) return 'Risk tanımı en fazla 300 karakter olabilir.';
                return null;
            case 'description':
                return value.description.length > 2000 ? 'Açıklama en fazla 2000 karakter olabilir.' : null;
            case 'mitigation':
                return value.mitigation.length > 2000 ? 'Önleyici aksiyon en fazla 2000 karakter olabilir.' : null;
            case 'ownerUserId':
                return value.ownerUserId === null ? 'Sorumlu seçilmelidir.' : null;
            default:
                return null;
        }
    }

    protected save(): void {
        this.submitted.set(true);
        this.serverErrors.set({});
        if (this.errorFor('title') || this.errorFor('description') || this.errorFor('mitigation')
            || this.errorFor('ownerUserId')) {
            return;
        }

        const value = this.form.getRawValue();
        const id = this.riskId();
        const body: SaveRisk = {
            title: value.title.trim(),
            description: value.description.trim() || null,
            categoryId: value.categoryId,
            probability: Number(value.probability),
            impact: Number(value.impact),
            mitigation: value.mitigation.trim() || null,
            ownerUserId: value.ownerUserId!,
            ...(id === null ? {} : { status: value.status }),
        };

        const request = id === null
            ? this.riskService.create(this.projectId(), body)
            : this.riskService.update(this.projectId(), id, body);

        this.saving.set(true);
        request.subscribe({
            next: risk => {
                this.saving.set(false);
                this.toast.success('Risk kaydedildi.');
                this.saved.emit(risk);
            },
            error: err => {
                this.saving.set(false);
                this.serverErrors.set(fieldErrorsOf(err));
            },
        });
    }
}
