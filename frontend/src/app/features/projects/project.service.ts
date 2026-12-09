import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { showsFieldErrors } from '../../core/http/problem-details';
import { PagedResult } from '../../shared/models/paged-result';
import { Permission } from '../../shared/models/permission';
import { ProjectStatus } from '../../shared/models/project-status';
import { UserLookup } from '../../shared/models/user-summary';
import { Project, ProjectFilter, ProjectInput, ProjectListItem } from './project.model';
import { ProjectSummary } from './project-summary/project-summary.model';
import { RequestDecision, RequestDecisionForm } from './request-decisions/request-decision';

/** Calls to the Projects API. Screens never call HttpClient directly. Contract: docs/projects-api.md */
@Injectable({ providedIn: 'root' })
export class ProjectService {
  private readonly _http = inject(HttpClient);
  private readonly _baseUrl = '/api/v1/projects';

  /** Filtered, paged list; newest request first. Empty filter values are not sent; a list is sent as repeated keys. */
  list(filter: ProjectFilter): Observable<PagedResult<ProjectListItem>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(filter)) {
      if (Array.isArray(value)) {
        value.forEach(item => (params = params.append(key, String(item))));
      } else if (value !== undefined && value !== null && value !== '') {
        params = params.set(key, String(value));
      }
    }
    return this._http.get<PagedResult<ProjectListItem>>(this._baseUrl, { params });
  }

  /** The overview on top of "Genel Bilgiler" (Faz 5 · F1), counted from the project's records. */
  summary(projectId: number): Observable<ProjectSummary> {
    return this._http.get<ProjectSummary>(`${this._baseUrl}/${projectId}/summary`);
  }

  /** One project with all its details. */
  get(projectId: number): Observable<Project> {
    return this._http.get<Project>(`${this._baseUrl}/${projectId}`);
  }

  /**
   * Opens a new request (only a business analyst can). The form shows 400 field errors itself,
   * so the error interceptor does not also show an alert for them.
   */
  create(input: ProjectInput): Observable<Project> {
    return this._http.post<Project>(this._baseUrl, input, { context: showsFieldErrors() });
  }

  /**
   * Updates the basic information of a project that takes records (409 otherwise).
   * Status and priority are not sent: the status endpoints own them.
   */
  update(projectId: number, input: ProjectInput): Observable<Project> {
    return this._http.put<Project>(`${this._baseUrl}/${projectId}`, input, { context: showsFieldErrors() });
  }

  /**
   * Moves the project to another status (karar 17b). Closing and reopening need Proje Yönetimi, leaving
   * Reddedildi / Ertelendi needs Onay; those two are set with reject / postpone.
   */
  changeStatus(projectId: number, status: ProjectStatus): Observable<Project> {
    return this._http.put<Project>(`${this._baseUrl}/${projectId}/status`, { status });
  }

  /** rejection decision (Onay). */
  reject(projectId: number, decision: RequestDecisionForm): Observable<Project> {
    return this._http.post<Project>(`${this._baseUrl}/${projectId}/reject`, { decision });
  }

  /** postponement decision with the re-evaluation date (Onay). */
  postpone(projectId: number, decision: RequestDecisionForm, reevaluationDate: string): Observable<Project> {
    return this._http.post<Project>(`${this._baseUrl}/${projectId}/postpone`, { decision, reevaluationDate });
  }

  /** Takes a postponed or rejected project back to an open status (Onay); Değerlendirmede when not given. */
  resume(projectId: number, status: ProjectStatus | null = null): Observable<Project> {
    return this._http.post<Project>(`${this._baseUrl}/${projectId}/resume`, { status });
  }

  /** The project's filled-in rejection / postponement decisions, newest first. */
  requestDecisions(projectId: number): Observable<RequestDecision[]> {
    return this._http.get<RequestDecision[]>(`${this._baseUrl}/${projectId}/request-decisions`);
  }

  /** Active users for pickers: ?permission=Analysis for analysts, ProjectManagement for project managers. */
  users(permission?: Permission): Observable<UserLookup[]> {
    const params = permission ? new HttpParams().set('permission', permission) : undefined;
    return this._http.get<UserLookup[]>('/api/v1/users', { params });
  }
}
