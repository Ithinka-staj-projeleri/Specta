import { navGroupsFor } from '../../../core/layout/sidebar/sidebar.component';
import { isValidOrganizationUrl, syncSummary } from './azure-devops';

// Faz 9 · I5 rules (docs/azure-devops.md → 8, 10, 11).

describe('Azure DevOps organization address', () => {
    it('accepts only the two Azure DevOps forms, like the backend', () => {
        expect(isValidOrganizationUrl('https://dev.azure.com/ornek')).toBe(true);
        expect(isValidOrganizationUrl('https://dev.azure.com/ornek-kurum/')).toBe(true);
        expect(isValidOrganizationUrl(' https://ornek.visualstudio.com ')).toBe(true);
        expect(isValidOrganizationUrl('http://dev.azure.com/ornek')).toBe(false);
        expect(isValidOrganizationUrl('https://dev.azure.com/ornek/proje')).toBe(false);
        expect(isValidOrganizationUrl('https://dev.azure.com.evil.com/ornek')).toBe(false);
        expect(isValidOrganizationUrl('https://intranet.local/ornek')).toBe(false);
        expect(isValidOrganizationUrl('https://dev.azure.com/' + 'a'.repeat(51))).toBe(false);
        expect(isValidOrganizationUrl('')).toBe(false);
    });
});

describe('"Şimdi eşitle" result', () => {
    it('names only what happened', () => {
        expect(syncSummary({ pushed: 3, pulled: 1, failed: 0 })).toBe('3 görev gönderildi, 1 değişiklik alındı.');
        expect(syncSummary({ pushed: 0, pulled: 0, failed: 2 })).toBe('2 görev gönderilemedi.');
        expect(syncSummary({ pushed: 0, pulled: 0, failed: 0 })).toBe('Eşitlenecek değişiklik yok.');
    });
});

describe('Integrations menu', () => {
    it('is shown to the company administrator only', () => {
        const paths = (isTenantAdmin: boolean) =>
            navGroupsFor({ isPlatformAdmin: false, isTenantAdmin }).flatMap(g => g.items.map(i => i.path));
        expect(paths(true)).toContain('/admin/integrations');
        expect(paths(false)).not.toContain('/admin/integrations');
        expect(navGroupsFor({ isPlatformAdmin: true, isTenantAdmin: false }).flatMap(g => g.items.map(i => i.path)))
            .not.toContain('/admin/integrations');
    });
});
