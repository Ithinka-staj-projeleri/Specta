import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { showsFieldErrors } from '../../core/http/problem-details';
import { TemplateDraft } from '../agents/models/template-draft';
import { EddxPage, ProjectTemplate, ProjectTemplateListItem, SaveProjectTemplate } from './models/project-template';

/** The company's project templates. Contract: docs/work-items.md → 4.6 */
@Injectable({ providedIn: 'root' })
export class ProjectTemplateService {
    private readonly http = inject(HttpClient);
    private readonly baseUrl = '/api/v1/project-templates';

    /** activeOnly for the new project form. */
    list(activeOnly = false): Observable<ProjectTemplateListItem[]> {
        const params = activeOnly ? new HttpParams().set('activeOnly', 'true') : undefined;
        return this.http.get<ProjectTemplateListItem[]>(this.baseUrl, { params });
    }

    get(id: number): Observable<ProjectTemplate> {
        return this.http.get<ProjectTemplate>(`${this.baseUrl}/${id}`);
    }

    /** Company administrator only. The editor shows 400 field errors itself; 409 (name taken) comes as a message. */
    create(body: SaveProjectTemplate): Observable<ProjectTemplate> {
        return this.http.post<ProjectTemplate>(this.baseUrl, body, { context: showsFieldErrors() });
    }

    update(id: number, body: SaveProjectTemplate): Observable<ProjectTemplate> {
        return this.http.put<ProjectTemplate>(`${this.baseUrl}/${id}`, body, { context: showsFieldErrors() });
    }

    /** A new template from the project's milestones and work items. */
    fromProject(projectId: number, name: string, description: string | null): Observable<ProjectTemplate> {
        return this.http.post<ProjectTemplate>(`${this.baseUrl}/from-project/${projectId}`, { name, description });
    }

    /** The pages (flows) of an Edraw diagram; the file is read and not kept. */
    eddxPages(file: File): Observable<EddxPage[]> {
        const body = new FormData();
        body.append('file', file, file.name);
        return this.http.post<EddxPage[]>(`${this.baseUrl}/eddx/pages`, body);
    }

    /** One page of the diagram as a draft for the editor; nothing is saved. */
    eddxDraft(file: File, page: number): Observable<TemplateDraft> {
        const body = new FormData();
        body.append('file', file, file.name);
        body.append('page', String(page));
        return this.http.post<TemplateDraft>(`${this.baseUrl}/eddx/draft`, body);
    }
}
