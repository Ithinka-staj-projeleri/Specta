import { OpenIssueType } from '../../open-issues/models/open-issue';

export type MeetingSuggestionsStatus = 'Pending' | 'Done' | 'Failed';
export type MeetingSuggestionState = 'Pending' | 'Added' | 'Dismissed';

/** One suggestion; owner is null when the minutes name nobody (and for a decision, owned by whoever adds it). */
export interface MeetingSuggestion {
  index: number;
  type: OpenIssueType;
  title: string;
  description: string | null;
  owner: { userId: number | null; name: string } | null;
  dueDate: string | null;
  evidence: string | null;
  warnings: string[];
  state: MeetingSuggestionState;
  openIssue: { id: number; code: string } | null;
}

/** GET /projects/{projectId}/meetings/{meetingId}/suggestions (docs/automations.md → 4.2); 204 when there is nothing to show. */
export interface MeetingSuggestions {
  runId: number;
  status: MeetingSuggestionsStatus;
  summary: string | null;
  items: MeetingSuggestion[];
  lastError: string | null;
  canRetry: boolean;
  createdAt: string;
  completedAt: string | null;
}
