import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { silentErrors } from '../../../core/http/problem-details';
import { MeetingSuggestions } from './meeting-suggestions';

/** The assistant's suggestions on minutes (docs/automations.md → 4.2). */
@Injectable({ providedIn: 'root' })
export class MeetingSuggestionsService {
  private readonly _http = inject(HttpClient);

  private url(projectId: number, meetingId: number): string {
    return `/api/v1/projects/${projectId}/meetings/${meetingId}/suggestions`;
  }

  /** Null when there is nothing to show. Read in the background, so a failure only hides the card. */
  get(projectId: number, meetingId: number): Observable<MeetingSuggestions | null> {
    return this._http.get<MeetingSuggestions | null>(this.url(projectId, meetingId), { context: silentErrors() });
  }

  add(projectId: number, meetingId: number, index: number): Observable<MeetingSuggestions | null> {
    return this._http.post<MeetingSuggestions | null>(`${this.url(projectId, meetingId)}/items/${index}/add`, {});
  }

  dismissItem(projectId: number, meetingId: number, index: number): Observable<MeetingSuggestions | null> {
    return this._http.post<MeetingSuggestions | null>(`${this.url(projectId, meetingId)}/items/${index}/dismiss`, {});
  }

  dismiss(projectId: number, meetingId: number): Observable<void> {
    return this._http.post<void>(`${this.url(projectId, meetingId)}/dismiss`, {});
  }

  retry(projectId: number, meetingId: number): Observable<MeetingSuggestions | null> {
    return this._http.post<MeetingSuggestions | null>(`${this.url(projectId, meetingId)}/retry`, {});
  }
}
