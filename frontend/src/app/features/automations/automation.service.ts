import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { PagedResult } from '../../shared/models/paged-result';
import { Automation, AutomationKind, AutomationList, AutomationRun } from './automation';

/** The "Otomasyonlar" menu (docs/automations.md → 5). */
@Injectable({ providedIn: 'root' })
export class AutomationService {
  private readonly _http = inject(HttpClient);
  private readonly _url = '/api/v1/automations';

  list(): Observable<AutomationList> {
    return this._http.get<AutomationList>(this._url);
  }

  setEnabled(kind: AutomationKind, isEnabled: boolean): Observable<Automation> {
    return this._http.put<Automation>(`${this._url}/${kind}`, { isEnabled });
  }

  runs(kind: AutomationKind | null, page: number, pageSize: number): Observable<PagedResult<AutomationRun>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (kind) params = params.set('kind', kind);
    return this._http.get<PagedResult<AutomationRun>>(`${this._url}/runs`, { params });
  }
}
