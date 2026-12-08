import { ProjectStatus, ProjectStatusCategory } from '../../shared/models/project-status';
import { UserSummary } from '../../shared/models/user-summary';
import { CustomValue } from './custom-fields/custom-field';

// Shapes of the Projects API. Contract: docs/projects-api.md
// Enum values are the backend's text values; Turkish labels are in project-labels.ts.

/** Shared with other modules (shared/models/project-status). */
export type { ProjectStatus, ProjectStatusCategory } from '../../shared/models/project-status';
export type RequestSource = 'Internal' | 'External' | 'Affiliated';
export type ProjectPriority = 'Low' | 'Medium' | 'High' | 'Urgent';
/** Tür: what the request is about. */
export type RequestType = 'Unsure' | 'Bug' | 'Discussion' | 'Feature';

/** Talep / proje or süreç iyileştirme önerisi (Faz 8, karar 16). An add-on is a Request with a parent project. */
export type ProjectKind = 'Request' | 'Improvement';

/** How far the project's work items are: completed among those not canceled. */
export interface WorkItemProgress {
  total: number;
  completed: number;
}

/** One row of the project list (GET /api/v1/projects). */
export interface ProjectListItem {
  id: number;
  /** Proje No: a plain number as text, e.g. "14". */
  code: string;
  name: string;
  /** Set only for an add-on (ek geliştirme); its code is then "14 / EG-01". */
  parentProject: ParentProject | null;
  status: ProjectStatus;
  statusCategory: ProjectStatusCategory;
  workItems: WorkItemProgress;
  type: RequestType;
  /** Atananlar, by name; empty when nobody is assigned. */
  assignees: UserSummary[];
  level: number | null;
  priority: ProjectPriority | null;
  /** When the request was recorded; UTC date and time, e.g. "2026-11-05T09:00:00Z". */
  createdAt: string;
  dueDate: string | null;
}

/** The project an add-on (ek geliştirme) belongs to. */
export interface ParentProject {
  id: number;
  code: string;
  name: string;
}

/** Project detail (GET /api/v1/projects/{id}). */
export interface Project extends Omit<ProjectListItem, 'workItems'> {
  kind: ProjectKind;
  description: string;
  /** İç / dış talep; no longer on the form, kept for Seviye & Uygunluk (customer fit is for external requests). */
  source: RequestSource;
  /** Talebi kayda alan. */
  createdBy: UserSummary;
  updatedAt: string | null;
  /** The company's own fields by key (Faz 7 · A6); values of inactive fields too. */
  customValues: Record<string, CustomValue>;
}

/**
 * What the request form sends (POST /api/v1/projects, later also PUT). The same for every company; anything else is
 * the company's own fields. Status and level are not here: the status endpoints and Assessment own them.
 */
export interface ProjectInput {
  /** Başlık. */
  name: string;
  /** Optional; empty text when not given. */
  description: string;
  type: RequestType;
  priority: ProjectPriority;
  /** Ek geliştirme: the project it belongs to; null for a new project. Never changes. */
  parentProjectId: number | null;
  /** New project only: the project template it starts from (Faz 8 · B7); its milestones and work items are added. */
  templateId?: number | null;
  /** Atananlar: any active users of the company; the whole list on an update. */
  assigneeIds: number[];
  dueDate: string | null;
  /** The company's active fields by key; empty values are left out. Inactive fields keep their saved value. */
  customValues: Record<string, CustomValue>;
}

/** List filters; all optional. status may be several: the Talepler tab is UnderReview, Aktif is Planned + Active. */
export interface ProjectFilter {
  status?: ProjectStatus[];
  search?: string;
  /** Projects this person works on: assigned to them, work item assignee or open issue owner. */
  personId?: number;
  /** Only the add-ons of this project. */
  parentProjectId?: number;
  /** Only projects an add-on can be opened on (accepted or closed new software projects). */
  acceptsAddOns?: boolean;
  page?: number;
  pageSize?: number;
}
