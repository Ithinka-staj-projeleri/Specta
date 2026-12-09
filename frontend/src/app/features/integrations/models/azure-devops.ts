/** Azure DevOps integration (Faz 9 · I5). Contract: docs/azure-devops.md → 6, 10. */

export interface AzureDevOpsActor { id: number; fullName: string; }

export interface AzureDevOpsConnection {
    connected: boolean;
    organizationUrl: string | null;
    /** Last four characters of the saved token; the token itself never comes back. */
    tokenHint: string | null;
    isActive: boolean;
    lastCheckedAt: string | null;
    lastError: string | null;
    actor: AzureDevOpsActor | null;
}

/** An empty token keeps the saved one. */
export interface SaveAzureDevOpsConnection { organizationUrl: string; token: string | null; isActive: boolean; }

export interface AzureDevOpsProject { id: string; name: string; }
export interface AzureDevOpsState { name: string; category: string; }
export interface AzureDevOpsWorkItemType { name: string; states: AzureDevOpsState[]; hasPriority: boolean; }

export interface AzureDevOpsProjectLink {
    /** False: the company has no active connection; nothing of Azure DevOps is shown. */
    available: boolean;
    linked: boolean;
    azureProjectId: string | null;
    azureProjectName: string | null;
    workItemType: string | null;
    areaPath: string | null;
    pending: number;
    synced: number;
    failed: number;
    connectionError: string | null;
}

export interface SaveAzureDevOpsProjectLink {
    azureProjectId: string;
    workItemType: string;
    areaPath: string | null;
    sendExistingItems: boolean;
}

export type AzureDevOpsSyncStatus = 'Pending' | 'Synced' | 'Failed' | 'Paused';

export interface AzureDevOpsWorkItemLink {
    workItemId: number;
    externalId: number | null;
    url: string | null;
    externalState: string | null;
    status: AzureDevOpsSyncStatus;
    lastSyncedAt: string | null;
    lastError: string | null;
}

export interface AzureDevOpsSyncResult { pushed: number; pulled: number; failed: number; }

export const AZURE_DEVOPS_SYNC_STATUS_LABELS: Record<AzureDevOpsSyncStatus, string> = {
    Pending: 'Gönderilecek',
    Synced: 'Eşitlendi',
    Failed: 'Hata',
    Paused: 'Durduruldu',
};

/** Same rule as the backend (AzureDevOpsRules.NormalizeOrganizationUrl). */
export function isValidOrganizationUrl(url: string): boolean {
    const value = url.trim();
    return /^https:\/\/dev\.azure\.com\/[A-Za-z0-9-]{1,50}\/?$/.test(value)
        || /^https:\/\/[A-Za-z0-9-]{1,50}\.visualstudio\.com\/?$/.test(value);
}

/** "3 görev gönderildi, 1 değişiklik alındı." — the result of "Şimdi eşitle". */
export function syncSummary(result: AzureDevOpsSyncResult): string {
    const parts: string[] = [];
    if (result.pushed) parts.push(`${result.pushed} görev gönderildi`);
    if (result.pulled) parts.push(`${result.pulled} değişiklik alındı`);
    if (result.failed) parts.push(`${result.failed} görev gönderilemedi`);
    return parts.length ? `${parts.join(', ')}.` : 'Eşitlenecek değişiklik yok.';
}
