import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { showsFieldErrors } from '../../core/http/problem-details';
import { RequirementTypeOption, SaveRequirementType } from './models/requirement';

/** The company's requirement types. Contract: docs/requirements-documents-api.md → Gereksinim türleri */
@Injectable({ providedIn: 'root' })
export class RequirementTypeService {
    private readonly http = inject(HttpClient);
    private readonly baseUrl = '/api/v1/requirement-types';

    /** Inactive types too unless activeOnly: a requirement keeps showing a type that was deactivated later. */
    list(activeOnly = false): Observable<RequirementTypeOption[]> {
        const params = activeOnly ? new HttpParams().set('activeOnly', 'true') : undefined;
        return this.http.get<RequirementTypeOption[]>(this.baseUrl, { params });
    }

    /** Company administrator only; 409 when the name is taken. */
    create(body: SaveRequirementType): Observable<RequirementTypeOption> {
        return this.http.post<RequirementTypeOption>(this.baseUrl, body, { context: showsFieldErrors() });
    }

    update(id: number, body: SaveRequirementType): Observable<RequirementTypeOption> {
        return this.http.put<RequirementTypeOption>(`${this.baseUrl}/${id}`, body, { context: showsFieldErrors() });
    }
}
