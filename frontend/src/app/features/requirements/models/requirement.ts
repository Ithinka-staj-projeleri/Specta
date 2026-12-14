import { BadgeTone } from '../../../shared/components/status-badge/status-badge.component';
import { UserSummary } from '../../../shared/models/user-summary';
import { WorkItemLink } from '../../work-items/models/work-item';

// Shapes of the Requirements API. Contract: docs/requirements-documents-api.md

export type RequirementPriority = 'MustHave' | 'ShouldHave' | 'CouldHave' | 'WontHave';
export type RequirementStatus = 'Draft' | 'InReview' | 'Approved' | 'Cancelled';

/** One of the company's requirement types (GET /api/v1/requirement-types). */
export interface RequirementTypeOption {
  id: number;
  name: string;
  isActive: boolean;
}

export interface SaveRequirementType {
  name: string;
  /** Only when editing. */
  isActive?: boolean;
}

/** MoSCoW. */
export const REQUIREMENT_PRIORITY_LABELS: Record<RequirementPriority, string> = {
  MustHave: 'Olmazsa olmaz',
  ShouldHave: 'Olmalı',
  CouldHave: 'Olabilir',
  WontHave: 'Bu sürümde yok',
};

export const REQUIREMENT_STATUS_LABELS: Record<RequirementStatus, string> = {
  Draft: 'Taslak',
  InReview: 'İncelemede',
  Approved: 'Onaylandı',
  Cancelled: 'İptal edildi',
};

export const REQUIREMENT_PRIORITY_TONES: Record<RequirementPriority, BadgeTone> = {
  MustHave: 'warn',
  ShouldHave: 'info',
  CouldHave: 'neutral',
  WontHave: 'neutral',
};

export const REQUIREMENT_STATUS_TONES: Record<RequirementStatus, BadgeTone> = {
  Draft: 'neutral',
  InReview: 'info',
  Approved: 'ok',
  Cancelled: 'bad',
};

/** A row of GET /api/v1/projects/{projectId}/requirements. */
export interface RequirementListItem {
  id: number;
  code: string;
  /** Optional; the type's name is shown even after the type is made inactive. */
  typeId: number | null;
  typeName: string | null;
  title: string;
  priority: RequirementPriority;
  status: RequirementStatus;
  progress: RequirementProgress;
}

/** The work items done for the requirement: canceled and duplicate ones are not counted. Never stored. */
export interface RequirementProgress {
  total: number;
  done: number;
}

export interface Requirement extends RequirementListItem {
  projectId: number;
  description: string | null;
  acceptanceCriteria: string | null;
  createdBy: UserSummary;
  /** UTC date and time, e.g. "2026-11-09T09:00:00Z". */
  createdAt: string;
  updatedAt: string | null;
  /** Every work item done for the requirement, canceled ones too, by code. */
  workItems: WorkItemLink[];
}

/** List filters; all optional. */
export interface RequirementFilter {
  status?: RequirementStatus;
  typeId?: number;
  priority?: RequirementPriority;
  search?: string;
  /** Only requirements not turned into work yet. */
  withoutWorkItems?: boolean;
}

/** POST and PUT body. A new record always starts as Draft; the status is changed separately. */
export interface SaveRequirement {
  typeId: number | null;
  title: string;
  description: string | null;
  acceptanceCriteria: string | null;
  priority: RequirementPriority;
}
