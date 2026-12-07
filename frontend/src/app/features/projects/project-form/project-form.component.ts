import { Component, computed, effect, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormBuilder,
  FormControl,
  FormRecord,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
  Validators,
} from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, map, of } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { newRequestBlockedMessage } from '../../../shared/models/permission';
import { takesRecords } from '../../../shared/models/project-status';
import { UserLookup, UserSummary } from '../../../shared/models/user-summary';
import { TenantService } from '../../tenants/tenant.service';
import { RequestDraft } from '../../agents/models/request-draft';
import {
  REQUEST_CHANNEL_LABELS,
  REQUEST_FORM_SOURCE_OPTIONS,
  REQUEST_SOURCE_LABELS,
  REQUEST_TYPE_LABELS,
} from '../project-labels';
import { CustomField, toCustomValue } from '../custom-fields/custom-field';
import { CustomFieldService } from '../custom-fields/custom-field.service';
import { ProjectInput, RequestChannel, RequestSource, RequestType } from '../project.model';
import { ProjectTemplateService } from '../../work-items/project-template.service';
import { ProjectService } from '../project.service';
import { RequestEmailAssistantComponent } from '../request-email-assistant/request-email-assistant.component';

/** Required, and only spaces does not count as filled in (same as the API). */
const notBlank: ValidatorFn = (control) =>
  typeof control.value === 'string' && control.value.trim() === '' ? { required: true } : null;

/** "Bitiş tarihi talep tarihinden önce olamaz." Dates are "yyyy-MM-dd", so text comparison works. */
const dueNotBeforeRequest: ValidatorFn = (group: AbstractControl): ValidationErrors | null => {
  const requested = group.get('requestDate')?.value as string | null;
  const due = group.get('dueDate')?.value as string | null;
  return requested && due && due < requested ? { dueBeforeRequest: true } : null;
};

/** An add-on needs its project (same as the API). */
const addOnHasProject: ValidatorFn = (group: AbstractControl): ValidationErrors | null =>
  group.get('requestType')?.value === 'AdditionalModule' && !group.get('parentProjectId')?.value
    ? { parentProjectMissing: true }
    : null;

/** "Diğer: ____" has to be filled in when the channel is Other (same as the API). */
const otherChannelText: ValidatorFn = (group: AbstractControl): ValidationErrors | null => {
  const channel = group.get('requestChannel')?.value as RequestChannel | null;
  const other = (group.get('requestChannelOther')?.value as string | null) ?? '';
  return channel === 'Other' && other.trim() === '' ? { otherChannelMissing: true } : null;
};

/** Today in the user's time zone as "yyyy-MM-dd" (the form suggests it as the request date). */
function today(): string {
  const now = new Date();
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/** Adds the currently assigned person to a picker list if they are not in it (e.g. deactivated since). */
function withAssigned(users: UserLookup[], assigned: UserSummary | null | undefined): UserSummary[] {
  return assigned && !users.some((user) => user.id === assigned.id) ? [assigned, ...users] : users;
}

/** Optional text: trimmed, and only spaces is sent as "not given". */
function textOrNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

/** Turkish messages for the client-side checks; the same texts the API uses. */
const MESSAGES: Record<string, Record<string, string>> = {
  name: { required: 'Proje adı zorunludur.', maxlength: 'Proje adı en fazla 200 karakter olabilir.' },
  description: { required: 'Açıklama zorunludur.', maxlength: 'Açıklama en fazla 2000 karakter olabilir.' },
  source: { required: 'Talep kaynağı zorunludur.' },
  requestChannel: { required: 'Talep kanalı zorunludur.' },
  requestType: { required: 'Talep türü zorunludur.' },
  customerName: { required: 'Talep sahibi zorunludur.', maxlength: 'Talep sahibi en fazla 200 karakter olabilir.' },
  requesterName: {
    required: 'Talebi ileten kişi zorunludur.',
    maxlength: 'Talebi ileten kişi en fazla 200 karakter olabilir.',
  },
  requesterContact: { maxlength: 'İletişim bilgisi en fazla 200 karakter olabilir.' },
  requestChannelOther: { maxlength: 'Diğer talep kanalı en fazla 200 karakter olabilir.' },
  notes: { maxlength: 'Notlar en fazla 2000 karakter olabilir.' },
  requestDate: { required: 'Talep tarihi zorunludur.' },
};

/**
 * The request form ("Yeni talep"), in the order of the company's Talep Kayıt Formu.
 * Contract: docs/projects-api.md → CreateProjectDto.
 * Rules are checked here first; the API checks them again and its 400 messages appear under the same fields.
 */
@Component({
  selector: 'app-project-form',
  imports: [ReactiveFormsModule, RouterLink, RequestEmailAssistantComponent],
  templateUrl: './project-form.component.html',
  styleUrl: './project-form.component.scss',
})
export class ProjectFormComponent {
  private readonly _fb = inject(FormBuilder);
  private readonly _route = inject(ActivatedRoute);
  private readonly _router = inject(Router);
  private readonly _projectService = inject(ProjectService);
  private readonly _auth = inject(AuthService);
  private readonly _customFieldService = inject(CustomFieldService);

  /** The company's own fields (Faz 7 · A6), in form order. None: the section is not shown. */
  private readonly _customFields = rxResource({ stream: () => this._customFieldService.list() });
  readonly customFields = computed<CustomField[]>(() =>
    this._customFields.hasValue() ? this._customFields.value() : [],
  );

  readonly channelOptions = Object.entries(REQUEST_CHANNEL_LABELS) as [RequestChannel, string][];
  /**
   * Talep türü on the edit form. New project and add-on are different records of different kinds, so a new project
   * cannot become an add-on (and the other way round); the type of an add-on is fixed.
   */
  readonly typeOptions = computed(() =>
    (Object.entries(REQUEST_TYPE_LABELS) as [RequestType, string][]).filter(
      ([type]) => (type === 'AdditionalModule') === !!this.existing()?.parentProject,
    ),
  );

  /** Set on /projects/:projectId/edit; absent on /requests/new. */
  readonly projectId = toSignal(
    this._route.paramMap.pipe(map((params) => (params.has('projectId') ? Number(params.get('projectId')) : null))),
    { requireSync: true },
  );
  readonly isEdit = computed(() => this.projectId() !== null);

  /** The company's administrators, for "whom to ask" when a new request cannot be opened (karar 2b). */
  private readonly _admins = toSignal(
    inject(TenantService).current().pipe(map(t => t.admins), catchError(() => of([] as string[]))),
    { initialValue: [] as string[] },
  );

  /**
   * A new request without "Analiz": the form is replaced by what is missing and whom to ask
   * (the API answers 403 with the same text). The button that leads here is shown to everyone.
   */
  readonly newRequestBlocked = computed(() =>
    !this.isEdit() && !this._auth.hasPermission('Analysis') ? newRequestBlockedMessage(this._admins()) : null);

  /** /requests/new?parentProjectId=14 (from a project's "Ek Geliştirmeler" tab) opens an add-on of that project. */
  private readonly _parentFromLink = toSignal(
    this._route.queryParamMap.pipe(map((params) => Number(params.get('parentProjectId')) || null)),
    { requireSync: true },
  );

  /** Projects an add-on can be opened on, for the "İlgili proje" list. Loaded only for a new request. */
  private readonly _parents = rxResource({
    params: () => (this.isEdit() ? undefined : true),
    stream: () => this._projectService.list({ acceptsAddOns: true, pageSize: 100 }).pipe(map((page) => page.items)),
  });
  readonly parents = computed(() => (this._parents.hasValue() ? this._parents.value() : []));

  /** The company's active project templates (Faz 8 · B7). Loaded only for a new request; the choice is hidden without any. */
  private readonly _templateService = inject(ProjectTemplateService);
  private readonly _templates = rxResource({
    params: () => (this.isEdit() ? undefined : true),
    stream: () => this._templateService.list(true),
  });
  readonly templates = computed(() => (this._templates.hasValue() ? this._templates.value() : []));

  /** The project being edited. Not loaded for a new request (params undefined = idle). */
  private readonly _existing = rxResource({
    params: () => this.projectId() ?? undefined,
    stream: ({ params }) => this._projectService.get(params),
  });

  // A resource throws when its value is read in the error state (e.g. the API is down),
  // which would stop the whole screen from updating. Read it only when there is a value.
  readonly existing = computed(() => (this._existing.hasValue() ? this._existing.value() : undefined));
  readonly loadFailed = computed(() => !!this._existing.error());

  /**
   * The form's two sources. A record opened with another source (İlişkili şirket, e.g. through the API) keeps it
   * as a third option, so editing it does not silently change it.
   */
  readonly sourceOptions = computed<[RequestSource, string][]>(() => {
    const source = this.existing()?.source;
    return source && !REQUEST_FORM_SOURCE_OPTIONS.some(([value]) => value === source)
      ? [...REQUEST_FORM_SOURCE_OPTIONS, [source, REQUEST_SOURCE_LABELS[source]]]
      : REQUEST_FORM_SOURCE_OPTIONS;
  });

  /** A project that takes no records (closed, postponed, rejected…) keeps its information (API: 409). */
  readonly locked = computed(() => !!this.existing() && !takesRecords(this.existing()!.status));

  /** Every active user of the company: the owner (Sorumlu) needs no permission. */
  private readonly _users = rxResource({ stream: () => this._projectService.users() });

  // The owner stays in the list even if they were deactivated since, so the form does not
  // silently show "Atanmadı" for them.
  readonly owners = computed(() =>
    withAssigned(this._users.hasValue() ? this._users.value() : [], this.existing()?.owner),
  );

  readonly form = this._fb.group(
    {
      name: this._fb.nonNullable.control('', [Validators.required, notBlank, Validators.maxLength(200)]),
      requestDate: this._fb.control<string | null>(today(), Validators.required),
      description: this._fb.nonNullable.control('', [Validators.required, notBlank, Validators.maxLength(2000)]),
      requestChannel: this._fb.control<RequestChannel | null>(null, Validators.required),
      requestChannelOther: this._fb.nonNullable.control('', Validators.maxLength(200)),
      source: this._fb.control<RequestSource | null>(null, Validators.required),
      // A new request shows only the company form; the fields below start with what fits a new request in Talepler
      // and can be changed on the edit form (the offer only until step 4).
      requestType: this._fb.control<RequestType | null>('NewProject', Validators.required),
      parentProjectId: this._fb.control<number | null>(null),
      templateId: this._fb.control<number | null>(null),
      // "Offer" skips nothing, so it is the safe start; "no offer" is set on the edit form before step 4.
      customerName: this._fb.nonNullable.control('', [Validators.required, notBlank, Validators.maxLength(200)]),
      requesterName: this._fb.nonNullable.control('', [Validators.required, notBlank, Validators.maxLength(200)]),
      requesterContact: this._fb.nonNullable.control('', Validators.maxLength(200)),
      notes: this._fb.nonNullable.control('', Validators.maxLength(2000)),
      // The one who registers the request is its owner until changed.
      ownerId: this._fb.control<number | null>(this._auth.user()?.id ?? null),
      dueDate: this._fb.control<string | null>(null),
      // One control per active company field, added when the fields load (keyed like the API's "customValues.{key}").
      customValues: new FormRecord<FormControl<unknown>>({}),
    },
    { validators: [dueNotBeforeRequest, otherChannelText, addOnHasProject] },
  );

  readonly saving = signal(false);
  private readonly _submitted = signal(false);

  /** Follows the form, so the template can show the add-on fields. */
  readonly requestType = toSignal(this.form.controls.requestType.valueChanges, {
    initialValue: this.form.controls.requestType.value,
  });
  readonly isAddOn = computed(() => this.requestType() === 'AdditionalModule');
  private readonly _parentId = toSignal(this.form.controls.parentProjectId.valueChanges, { initialValue: null });

  /** What "Proje No" shows before saving: the number comes on save; an add-on shows its project's number. */
  readonly codePreview = computed(() => {
    const existing = this.existing();
    if (existing) {
      return existing.code;
    }
    const parent = this.isAddOn() ? this.parents().find((p) => p.id === Number(this._parentId())) : undefined;
    return parent ? `${parent.code} / EG-…` : 'Otomatik';
  });

  constructor() {
    // Edit: fill the form once the project has loaded; lock it if the project is no longer active.
    effect(() => {
      const project = this.existing();
      if (!project) {
        return;
      }
      this.form.reset({
        name: project.name,
        requestDate: project.requestDate,
        description: project.description,
        requestChannel: project.requestChannel,
        requestChannelOther: project.requestChannelOther ?? '',
        source: project.source,
        requestType: project.requestType,
        parentProjectId: project.parentProject?.id ?? null,
        customerName: project.customerName,
        requesterName: project.requesterName,
        requesterContact: project.requesterContact ?? '',
        notes: project.notes ?? '',
        ownerId: project.owner?.id ?? null,
        dueDate: project.dueDate,
        customValues: project.customValues,
      });
      if (project.status !== 'Active') {
        this.form.disable();
      }
    });

    // A control for each company field, filled with the record's value when editing. Fields and the record load
    // separately, so whichever comes last fills the value.
    effect(() => {
      const fields = this.customFields();
      const saved = this.existing()?.customValues ?? {};
      const group = this.form.controls.customValues;
      for (const field of fields) {
        if (group.contains(field.key)) {
          continue;
        }
        const validators = field.isRequired ? [Validators.required, notBlank] : [];
        if (field.type === 'Text') {
          validators.push(Validators.maxLength(500));
        }
        const control = new FormControl<unknown>(saved[field.key] ?? null, validators);
        if (this.locked()) {
          control.disable();
        }
        group.addControl(field.key, control);
      }
    });

    // An add-on keeps its type; its project is shown, not edited.
    effect(() => {
      if (this.existing()?.parentProject) {
        this.form.controls.requestType.disable();
      }
    });

    // Opened from a project's "Ek Geliştirmeler" tab: an add-on of that project.
    const parentFromLink = this._parentFromLink();
    if (!this.isEdit() && parentFromLink) {
      this.form.patchValue({ requestType: 'AdditionalModule', parentProjectId: parentFromLink });
    }

    // Choosing the project fills in the talep sahibi of that project, if it is still empty.
    effect(() => {
      const parent = this.parents().find((p) => p.id === Number(this._parentId()));
      if (this.isAddOn() && parent && !this.form.controls.customerName.value.trim()) {
        this.form.controls.customerName.setValue(parent.customerName);
      }
    });
  }

  /**
   * "E-postadan doldur": fills only what the person has not touched yet, so nothing they typed is overwritten.
   * A new request offers only a new project or an add-on; another suggested type is left for the person.
   */
  applyDraft(draft: RequestDraft): void {
    const c = this.form.controls;
    const fillText = (control: typeof c.name, value: string | null) => {
      if (value && (control.pristine || !control.value.trim())) {
        control.setValue(value);
      }
    };
    fillText(c.name, draft.name);
    fillText(c.description, draft.description);
    fillText(c.customerName, draft.customerName);
    fillText(c.requesterName, draft.requesterName);
    fillText(c.requesterContact, draft.requesterContact);
    fillText(c.notes, draft.notes);

    if (draft.requestDate && c.requestDate.pristine) {
      c.requestDate.setValue(draft.requestDate);
    }
    if (draft.dueDate && !c.dueDate.value) {
      c.dueDate.setValue(draft.dueDate);
    }
    if (c.requestChannel.value === null) {
      c.requestChannel.setValue('Email');
    }
    if ((draft.requestType === 'NewProject' || draft.requestType === 'AdditionalModule') && c.requestType.pristine) {
      c.requestType.setValue(draft.requestType);
    }
  }

  /** Where "İptal" and the back link go: the project when editing, the request list otherwise. */
  readonly backLink = computed(() =>
    this.isEdit() ? { path: ['/projects', this.projectId()], label: 'Projeye dön' } : { path: ['/requests'], label: 'Talepler' },
  );

  /** The message to show under a field, or null. Errors appear after the field is left or the form is sent. */
  errorFor(field: keyof typeof this.form.controls): string | null {
    const control = this.form.controls[field];
    if (!control.errors || !(control.touched || this._submitted())) {
      return null;
    }

    // A message from the API wins: it knows rules the screen cannot check.
    if (control.errors['server']) {
      return control.errors['server'] as string;
    }

    const firstError = Object.keys(control.errors)[0];
    return MESSAGES[field]?.[firstError] ?? 'Geçersiz değer.';
  }

  /** The message under a company field, or null; the API's message wins. */
  customErrorFor(key: string): string | null {
    const control = this.form.controls.customValues.get(key);
    if (!control?.errors || !(control.touched || this._submitted())) {
      return null;
    }
    if (control.errors['server']) {
      return control.errors['server'] as string;
    }
    if (control.errors['required']) {
      return 'Bu alan zorunludur.';
    }
    return control.errors['maxlength'] ? 'En fazla 500 karakter olabilir.' : 'Geçersiz değer.';
  }

  /** "Diğer" without its text: a form rule shown under the text box. */
  otherChannelError(): string | null {
    const other = this.form.controls.requestChannelOther;
    if (other.errors?.['server'] || other.errors?.['maxlength']) {
      return this.errorFor('requestChannelOther');
    }
    return this.form.errors?.['otherChannelMissing'] && (other.touched || this._submitted())
      ? 'Diğer talep kanalı yazılmalıdır.'
      : null;
  }

  /** An add-on without its project: a form rule shown under the project list. */
  parentProjectError(): string | null {
    const parent = this.form.controls.parentProjectId;
    if (parent.errors?.['server']) {
      return parent.errors['server'] as string;
    }
    return this.form.errors?.['parentProjectMissing'] && (parent.touched || this._submitted())
      ? 'Ek geliştirmenin ait olduğu proje seçilmelidir.'
      : null;
  }

  /** The two-date rule belongs to the form, but it is shown under the due date. */
  dueDateError(): string | null {
    const due = this.form.controls.dueDate;
    if (due.errors?.['server']) {
      return due.errors['server'] as string;
    }
    return this.form.errors?.['dueBeforeRequest'] && (due.touched || this._submitted())
      ? 'Bitiş tarihi talep tarihinden önce olamaz.'
      : null;
  }

  save(): void {
    this._submitted.set(true);
    if (this.form.invalid || this.saving() || this.locked()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    const projectId = this.projectId();
    const request =
      projectId === null
        ? this._projectService.create(this.toInput())
        : this._projectService.update(projectId, this.toInput());

    request.subscribe({
      next: (saved) => this._router.navigate(['/projects', saved.id]),
      error: (error: unknown) => {
        this.saving.set(false);
        this.showServerErrors(fieldErrorsOf(error));
      },
    });
  }

  /** Puts each 400 message from the API under its field; typing in the field clears it again. */
  private showServerErrors(errors: Record<string, string[]>): void {
    for (const [field, messages] of Object.entries(errors)) {
      const control = this.form.get(field);
      if (control && messages.length > 0) {
        control.setErrors({ ...control.errors, server: messages[0] });
        control.markAsTouched();
      }
    }
  }

  private toInput(): ProjectInput {
    // Raw value: locked fields are sent unchanged.
    const value = this.form.getRawValue();
    return {
      name: value.name.trim(),
      requestDate: value.requestDate!,
      description: value.description.trim(),
      requestChannel: value.requestChannel!,
      requestChannelOther: value.requestChannel === 'Other' ? textOrNull(value.requestChannelOther) : null,
      source: value.source!,
      requestType: value.requestType!,
      // A <select> gives text; the API wants a number or null. Only an add-on has a project.
      parentProjectId:
        value.requestType === 'AdditionalModule' && value.parentProjectId ? Number(value.parentProjectId) : null,
      // Only when opening the project; the API ignores it on an update.
      ...(this.isEdit() ? {} : { templateId: value.templateId ? Number(value.templateId) : null }),
      customerName: value.customerName.trim(),
      requesterName: value.requesterName.trim(),
      requesterContact: textOrNull(value.requesterContact),
      notes: textOrNull(value.notes),
      // A <select> gives text; the API wants a number or null.
      ownerId: value.ownerId ? Number(value.ownerId) : null,
      dueDate: value.dueDate || null,
      customValues: this.customValuesInput(value.customValues),
    };
  }

  /** Only the active fields that have a value; the API keeps the values of inactive fields itself. */
  private customValuesInput(raw: Record<string, unknown>): ProjectInput['customValues'] {
    const values: ProjectInput['customValues'] = {};
    for (const field of this.customFields()) {
      const value = toCustomValue(field, raw[field.key]);
      if (value !== null) {
        values[field.key] = value;
      }
    }
    return values;
  }
}
