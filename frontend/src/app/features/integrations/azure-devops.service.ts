import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { showsFieldErrors, silentErrors } from '../../core/http/problem-details';
import {
    AzureDevOpsConnection, AzureDevOpsProject, AzureDevOpsProjectLink, AzureDevOpsSyncResult, AzureDevOpsWorkItemLink,
    AzureDevOpsWorkItemType, SaveAzureDevOpsConnection, SaveAzureDevOpsProjectLink,
} from './models/azure-devops';

/** Azure DevOps endpoints (docs/azure-devops.md → 6). */
@Injectable({ providedIn: 'root' })
export class AzureDevOpsService {
    private readonly http = inject(HttpClient);
    private readonly url = '/api/v1/integrations/azure-devops';

    getConnection(): Observable<AzureDevOpsConnection> { return this.http.get<AzureDevOpsConnection>(this.url); }

    saveConnection(input: SaveAzureDevOpsConnection): Observable<AzureDevOpsConnection> {
        return this.http.put<AzureDevOpsConnection>(this.url, input, { context: showsFieldErrors() });
    }

    azureProjects(): Observable<AzureDevOpsProject[]> { return this.http.get<AzureDevOpsProject[]>(`${this.url}/projects`); }

    workItemTypes(azureProjectId: string): Observable<AzureDevOpsWorkItemType[]> {
        return this.http.get<AzureDevOpsWorkItemType[]>(`${this.url}/projects/${azureProjectId}/work-item-types`);
    }

    /** Read in the background on the project page: a failure only hides the Azure DevOps parts, no alert. */
    getLink(projectId: number): Observable<AzureDevOpsProjectLink> {
        return this.http.get<AzureDevOpsProjectLink>(`/api/v1/projects/${projectId}/azure-devops`, { context: silentErrors() });
    }

    saveLink(projectId: number, input: SaveAzureDevOpsProjectLink): Observable<AzureDevOpsProjectLink> {
        return this.http.put<AzureDevOpsProjectLink>(`/api/v1/projects/${projectId}/azure-devops`, input, { context: showsFieldErrors() });
    }

    removeLink(projectId: number): Observable<void> {
        return this.http.post<void>(`/api/v1/projects/${projectId}/azure-devops/remove`, {});
    }

    workItemLinks(projectId: number): Observable<AzureDevOpsWorkItemLink[]> {
        return this.http.get<AzureDevOpsWorkItemLink[]>(`/api/v1/projects/${projectId}/azure-devops/work-items`, { context: silentErrors() });
    }

    sync(projectId: number): Observable<AzureDevOpsSyncResult> {
        return this.http.post<AzureDevOpsSyncResult>(`/api/v1/projects/${projectId}/azure-devops/sync`, {});
    }

    sendWorkItem(projectId: number, workItemId: number): Observable<AzureDevOpsWorkItemLink> {
        return this.http.post<AzureDevOpsWorkItemLink>(`/api/v1/projects/${projectId}/work-items/${workItemId}/azure-devops`, {});
    }
}
