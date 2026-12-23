import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { catchError, of } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { PasswordLinkService } from '../../../core/auth/password-link.service';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { PERMISSIONS, PERMISSION_LABELS, Permission } from '../../../shared/models/permission';
import { PASSWORD_MIN_LENGTH, generateTemporaryPassword } from '../models/password';
import { ManagedUser } from '../models/managed-user';
import { UserAdminService } from '../user-admin.service';
import { ToastService } from '../../../shared/services/toast.service';

/**
 * New user of the company (invited by e-mail, or with a temporary password) or editing one: name, permissions, active, company administrator.
 * The e-mail is the sign-in name and never changes. Permissions are boxes, ticked one by one; there are no roles
 * or ready-made sets (docs/configurability.md → Ekranlar). Messages: docs/multi-tenancy.md → Hata mesajları.
 */
@Component({
    selector: 'app-user-form',
    imports: [FormsModule],
    templateUrl: './user-form.component.html',
    styleUrl: './user-form.component.scss',
})
export class UserFormComponent implements OnInit {
    private readonly toast = inject(ToastService);
    private readonly service = inject(UserAdminService);
    private readonly auth = inject(AuthService);

    /** null opens a new user. */
    readonly user = input<ManagedUser | null>(null);
    readonly saved = output<ManagedUser>();
    readonly cancelled = output<void>();

    /** The API's list; until it answers (or if it fails) the boxes use the built-in names. */
    private readonly catalog = toSignal(this.service.catalog().pipe(catchError(() => of(null))), { initialValue: null });
    protected readonly permissionOptions = computed(() =>
        this.catalog()?.permissions ?? PERMISSIONS.map(value => ({ value, name: PERMISSION_LABELS[value] })));

    /** The API refuses deactivating one's own account; the form does not offer it. */
    protected readonly isSelf = computed(() => this.user()?.id === this.auth.user()?.id);

    protected fullName = '';
    protected email = '';
    protected readonly permissions = signal<Permission[]>([]);
    protected isActive = true;
    protected isTenantAdmin = false;
    /** Without mail set up there is no choice: the user gets a temporary password. */
    protected readonly emailEnabled = toSignal(inject(PasswordLinkService).emailEnabled$, { initialValue: false });
    protected invite = true;
    protected get invites(): boolean {
        return this.emailEnabled() && this.invite;
    }

    protected temporaryPassword = generateTemporaryPassword();

    protected readonly saving = signal(false);
    protected readonly submitted = signal(false);
    protected readonly serverErrors = signal<Record<string, string[]>>({});

    ngOnInit(): void {
        const current = this.user();
        if (current) {
            this.fullName = current.fullName;
            this.email = current.email;
            this.permissions.set([...current.permissions]);
            this.isActive = current.isActive;
            this.isTenantAdmin = current.isTenantAdmin;
        }
    }

    protected has(permission: Permission): boolean {
        return this.permissions().includes(permission);
    }

    protected toggle(permission: Permission, on: boolean): void {
        this.permissions.update(list => on ? [...list.filter(p => p !== permission), permission] : list.filter(p => p !== permission));
    }

    protected newPassword(): void {
        this.temporaryPassword = generateTemporaryPassword();
    }

    /** The API's first message for the field, then the form's own check after a save attempt. */
    protected errorFor(field: string): string | null {
        const fromServer = this.serverErrors()[field];
        if (fromServer?.length) return fromServer[0];
        if (!this.submitted()) return null;

        switch (field) {
            case 'fullName': return this.fullName.trim() ? null : 'Ad soyad zorunludur.';
            case 'email':
                if (this.user()) return null;
                return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.email.trim()) ? null : 'Geçerli bir e-posta adresi girin.';
            case 'temporaryPassword':
                if (this.user() || this.invites) return null;
                return this.temporaryPassword.length >= PASSWORD_MIN_LENGTH ? null : `Parola en az ${PASSWORD_MIN_LENGTH} karakter olmalıdır.`;
            default: return null;
        }
    }

    protected save(): void {
        this.submitted.set(true);
        this.serverErrors.set({});
        if (['fullName', 'email', 'temporaryPassword'].some(f => this.errorFor(f))) {
            return;
        }

        // In the list's order, so the saved order does not depend on the clicking order.
        const permissions = PERMISSIONS.filter(p => this.has(p));
        const current = this.user();
        const request = current
            ? this.service.update(current.id, {
                fullName: this.fullName.trim(),
                permissions,
                isActive: this.isActive,
                isTenantAdmin: this.isTenantAdmin,
            })
            : this.service.create({
                fullName: this.fullName.trim(),
                email: this.email.trim(),
                permissions,
                isTenantAdmin: this.isTenantAdmin,
                temporaryPassword: this.invites ? undefined : this.temporaryPassword,
            });

        this.saving.set(true);
        request.subscribe({
            next: user => {
                this.saving.set(false);
                // The administrator changed their own permissions: the buttons follow at once.
                if (this.isSelf()) {
                    this.auth.refreshMe();
                }
                if (user.invitationSent === false) {
                    this.toast.error('Kullanıcı eklendi ama davet e-postası gönderilemedi. Listeden yeniden gönderin.');
                } else {
                    this.toast.success(user.invitationSent ? `Davet ${user.email} adresine gönderildi.` : 'Kullanıcı kaydedildi.');
                }
                this.saved.emit(user);
            },
            // Business rules ("Bu e-posta ile bir kullanıcı zaten var.") come as a message from the error interceptor.
            error: err => {
                this.saving.set(false);
                this.serverErrors.set(fieldErrorsOf(err));
            },
        });
    }
}
