import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of } from 'rxjs';
import { PagedResult } from '../../shared/models/paged-result';
import { KnowledgeAnswer, KnowledgeBaseStatus, KnowledgeDocument } from './models/knowledge-base';

const OFF: KnowledgeBaseStatus = { available: false, askEnabled: false, manageEnabled: false };

/** The company's Bilgi Bankası. Contract: docs/knowledge-base.md */
@Injectable({ providedIn: 'root' })
export class KnowledgeBaseService {
    private readonly http = inject(HttpClient);
    private readonly url = '/api/v1/knowledge-base';

    /** A failed check counts as "off": the page then says the knowledge base is not open. */
    status(): Observable<KnowledgeBaseStatus> {
        return this.http.get<KnowledgeBaseStatus>(`${this.url}/status`).pipe(catchError(() => of(OFF)));
    }

    /** The company's documents, newest first (one page of 100 is enough for now). */
    list(): Observable<KnowledgeDocument[]> {
        return this.http
            .get<PagedResult<KnowledgeDocument>>(`${this.url}/documents`, { params: { page: 1, pageSize: 100 } })
            .pipe(map(result => result.items));
    }

    /** One file in the form field "file"; the API reads, saves and indexes it. */
    upload(file: File): Observable<KnowledgeDocument> {
        const body = new FormData();
        body.append('file', file, file.name);
        return this.http.post<KnowledgeDocument>(`${this.url}/documents`, body);
    }

    reindex(id: number): Observable<KnowledgeDocument> {
        return this.http.post<KnowledgeDocument>(`${this.url}/documents/${id}/reindex`, {});
    }

    /** Takes the document out of the list and the search; its record and file are kept. */
    remove(id: number): Observable<void> {
        return this.http.post<void>(`${this.url}/documents/${id}/remove`, {});
    }

    /** The file itself. Fetched with the session's token, so it cannot be a plain link. */
    download(id: number): Observable<Blob> {
        return this.http.get(`${this.url}/documents/${id}/file`, { responseType: 'blob' });
    }

    ask(question: string): Observable<KnowledgeAnswer> {
        return this.http.post<KnowledgeAnswer>(`${this.url}/ask`, { question });
    }
}
