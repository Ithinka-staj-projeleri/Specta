import { Component, effect, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { LocalDatePipe } from '../../../shared/pipes/local-date-pipe';
import { AzureDevOpsService } from '../azure-devops.service';
import { isValidOrganizationUrl } from '../models/azure-devops';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

/**
 * /admin/integrations (company administrator): the company's Azure DevOps connection. The token is a password field; the
 * saved one is shown only by its last four characters and an empty box keeps it. Contract: docs/azure-devops.md → 6.1, 10.
 */
@Component({
    selector: 'app-integrations-page',
    imports: [SkeletonComponent, FormsModule, EmptyStateComponent, LocalDatePipe],
    templateUrl: './integrations-page.component.html',
    styleUrl: './integrations-page.component.scss',
})
export class IntegrationsPageComponent {
    private readonly service = inject(AzureDevOpsService);

    protected readonly connection = rxResource({ stream: () => this.service.getConnection() });

    protected organizationUrl = '';
    protected token = '';
    protected isActive = true;
    protected readonly saving = signal(false);
    protected readonly savedMessage = signal('');
    protected readonly errors = signal<Record<string, string[]>>({});

    constructor() {
        effect(() => {
            const value = this.connection.hasValue() ? this.connection.value() : undefined;
            if (value?.connected) {
                this.organizationUrl = value.organizationUrl ?? '';
                this.isActive = value.isActive;
            }
        });
    }

    protected changed(): void {
        this.savedMessage.set('');
        this.errors.set({});
    }

    protected errorFor(field: string): string | null {
        return this.errors()[field]?.[0] ?? null;
    }

    protected save(): void {
        const connected = this.connection.hasValue() && this.connection.value().connected;
        const errors: Record<string, string[]> = {};
        if (!isValidOrganizationUrl(this.organizationUrl)) {
            errors['organizationUrl'] = ['Adres https://dev.azure.com/kurum ya da https://kurum.visualstudio.com biçiminde olmalı.'];
        }
        if (!connected && !this.token.trim()) {
            errors['token'] = ['Erişim anahtarı zorunludur.'];
        }
        if (Object.keys(errors).length) {
            this.errors.set(errors);
            return;
        }

        this.saving.set(true);
        this.service.saveConnection({
            organizationUrl: this.organizationUrl.trim(),
            token: this.token.trim() || null,
            isActive: this.isActive,
        }).subscribe({
            next: value => {
                this.saving.set(false);
                this.token = '';
                this.connection.set(value);
                this.savedMessage.set(value.isActive ? 'Bağlantı denendi ve kaydedildi.' : 'Bağlantı kapatıldı.');
            },
            error: err => {
                this.saving.set(false);
                this.errors.set(fieldErrorsOf(err));
            },
        });
    }
}
