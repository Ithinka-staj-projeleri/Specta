import { RequestType } from '../project.model';

export type RequestTriageStatus = 'Pending' | 'Done' | 'Failed';
export type RequestTriageOutcome = 'Ready' | 'MissingInfo' | 'Duplicate';

/** GET /projects/{id}/triage (docs/automations.md → 4.1); 204 when there is nothing to show. */
export interface RequestTriage {
  runId: number;
  status: RequestTriageStatus;
  outcome: RequestTriageOutcome | null;
  message: string | null;
  suggestedType: RequestType | null;
  duplicateOf: { id: number; code: string; name: string } | null;
  lastError: string | null;
  canRetry: boolean;
  createdAt: string;
  completedAt: string | null;
}

export const TRIAGE_OUTCOME_LABELS: Record<RequestTriageOutcome, string> = {
  Ready: 'Karara hazır',
  MissingInfo: 'Bir bilgi eksik',
  Duplicate: 'Başka bir taleple aynı olabilir',
};
