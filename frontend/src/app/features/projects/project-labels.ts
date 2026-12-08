import { BadgeTone } from '../../shared/components/status-badge/status-badge.component';
import { ProjectStatus } from '../../shared/models/project-status';
import { UserSummary } from '../../shared/models/user-summary';
import { ProjectPriority, RequestSource, RequestType } from './project.model';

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
  Medium: 'Normal',
  High: 'Yüksek',
  Urgent: 'Acil',
};

/** Badge colour per priority: Acil red, Yüksek yellow, the rest grey. */
export const PROJECT_PRIORITY_TONES: Record<ProjectPriority, BadgeTone> = {
  Low: 'neutral',
  Medium: 'neutral',
  High: 'warn',
  Urgent: 'bad',
};

export const REQUEST_TYPE_LABELS: Record<RequestType, string> = {
  Unsure: 'Emin değilim',
  Bug: 'Hata',
  Discussion: 'Tartışma',
  Feature: 'Özellik',
};

export const REQUEST_SOURCE_LABELS: Record<RequestSource, string> = {
  Internal: 'Kurum içi',
  External: 'Dış (müşteri)',
  Affiliated: 'İlişkili şirket',
};


/** Atananlar as one line ("Ayşe Demir, Mert Kaya"); "Atanmadı" when nobody is assigned. */
export function assigneeNames(users: UserSummary[]): string {
  return users.length > 0 ? users.map((u) => u.fullName).join(', ') : 'Atanmadı';
}
