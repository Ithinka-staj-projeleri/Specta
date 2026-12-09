import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { showsFieldErrors } from '../../core/http/problem-details';
import { RiskCategoryOption, SaveRiskCategory } from './models/risk';

/** The company's risk categories. Contract: docs/risks-api.md → Risk kategorileri */
@Injectable({ providedIn: 'root' })
export class RiskCategoryService {
    private readonly http = inject(HttpClient);
    private readonly baseUrl = '/api/v1/risk-categories';

    /** Inactive categories too unless activeOnly: a risk keeps showing a category that was deactivated later. */
    list(activeOnly = false): Observable<RiskCategoryOption[]> {
        const params = activeOnly ? new HttpParams().set('activeOnly', 'true') : undefined;
        return this.http.get<RiskCategoryOption[]>(this.baseUrl, { params });
    }

    /** Company administrator only; 409 when the name is taken. */
    create(body: SaveRiskCategory): Observable<RiskCategoryOption> {
        return this.http.post<RiskCategoryOption>(this.baseUrl, body, { context: showsFieldErrors() });
    }

    update(id: number, body: SaveRiskCategory): Observable<RiskCategoryOption> {
        return this.http.put<RiskCategoryOption>(`${this.baseUrl}/${id}`, body, { context: showsFieldErrors() });
    }
}
