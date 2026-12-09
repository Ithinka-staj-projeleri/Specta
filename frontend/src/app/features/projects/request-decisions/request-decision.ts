// The rejection / postponement decision. Contract: docs/work-items.md → 4.7 (Faz 8: on the project, no longer on a step).

export type RequestDecisionKind = 'Reject' | 'Postpone';

export const REQUEST_DECISION_LABELS: Record<RequestDecisionKind, string> = {
    Reject: 'Ret',
    Postpone: 'Erteleme',
};

/** What the form sends (reject and postpone). */
export interface RequestDecisionForm {
    /** Date only, e.g. "2026-11-13". */
    decisionDate: string;
    explanation: string;
}

/** GET /api/v1/projects/{projectId}/request-decisions — newest first. */
export interface RequestDecision {
    id: number;
    decision: RequestDecisionKind;
    decisionDate: string;
    explanation: string;
    /** Only for a postponement. */
    reevaluationDate: string | null;
    recordedBy: { id: number; fullName: string };
    recordedAt: string;
}
