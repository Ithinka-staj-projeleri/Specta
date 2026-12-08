import { ProjectPriority, RequestType } from '../../projects/project.model';

/**
 * POST /api/v1/agents/request-draft — the new request form filled from an e-mail; nothing is saved.
 * A field is null when the e-mail does not say it. Who sent it is written at the end of the description.
 */
export interface RequestDraft {
    /** Başlık. */
    name: string | null;
    description: string | null;
    type: RequestType | null;
    priority: ProjectPriority | null;
    /** "yyyy-MM-dd" */
    dueDate: string | null;
    /** What to check before saving: guesses, values the form could not take. */
    warnings: string[];
    modelName: string;
}
