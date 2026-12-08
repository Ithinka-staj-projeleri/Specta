import { BadgeTone } from '../../shared/components/status-badge/status-badge.component';
import { ProjectStatus } from '../../shared/models/project-status';
import { ProjectPriority, RequestSource } from './project.model';

// Turkish text for the backend's enum values (AGENTS.md: everything on screen is Turkish).

/** Status names are shared with other modules, so they live in shared/models/project-status. */
export { PROJECT_STATUS_LABELS } from '../../shared/models/project-status';

/** Badge colour per status: waiting grey, running blue, finished green, stopped red, on hold or sent elsewhere yellow. */
export const PROJECT_STATUS_TONES: Record<ProjectStatus, BadgeTone> = {
  UnderReview: 'neutral',
  Planned: 'info',
  Active: 'info',
  Closed: 'ok',
  Rejected: 'bad',
  Lost: 'bad',
  Redirected: 'warn',
  Postponed: 'warn',
};

export const PROJECT_PRIORITY_LABELS: Record<ProjectPriority, string> = {
  Low: 'Düşük',
  Medium: 'Orta',
  High: 'Yüksek',
};

/** The request form's source options. İlişkili şirket is used only by the question bank, so it is not offered. */
export const REQUEST_FORM_SOURCE_OPTIONS: [RequestSource, string][] = [
  ['Internal', 'İç talep'],
  ['External', 'Dış talep (müşteri)'],
];

export const REQUEST_SOURCE_LABELS: Record<RequestSource, string> = {
  Internal: 'Kurum içi',
  External: 'Dış (müşteri)',
  Affiliated: 'İlişkili şirket',
};

