import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { silentErrors } from '../../../core/http/problem-details';
import { RequestTriage } from './request-triage';

/** The request's "Ön değerlendirme" (docs/automations.md → 4.1). */
@Injectable({ providedIn: 'root' })
export class RequestTriageService {
  private readonly _http = inject(HttpClient);

  private url(projectId: number): string {
    return `/api/v1/projects/${projectId}/triage`;
  }

  /** Null when there is nothing to show. Read in the background, so a failure only hides the card. */
  get(projectId: number): Observable<RequestTriage | null> {
    return this._http.get<RequestTriage | null>(this.url(projectId), { context: silentErrors() });
  }

  applyType(projectId: number): Observable<void> {
    return this._http.post<void>(`${this.url(projectId)}/apply-type`, {});
  }

  dismiss(projectId: number): Observable<void> {
    return this._http.post<void>(`${this.url(projectId)}/dismiss`, {});
  }

  retry(projectId: number): Observable<RequestTriage | null> {
    return this._http.post<RequestTriage | null>(`${this.url(projectId)}/retry`, {});
  }
}
