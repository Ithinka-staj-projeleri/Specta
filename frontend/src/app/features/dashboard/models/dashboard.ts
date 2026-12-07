import { UserSummary } from '../../../shared/models/user-summary';
import { CustomerFitRating } from '../../assessment/models/assessment';
import { OpenIssueStatus, OpenIssueType, Owner } from '../../open-issues/models/open-issue';
import { ProjectStatus } from '../../../shared/models/project-status';
import { WorkItemPriority, WorkItemStatus } from '../../work-items/models/work-item';
import { Permission } from '../../../shared/models/permission';
import { RiskStatus } from '../../risks/models/risk';

// Shapes of the Dashboard API. Contract: docs/dashboard-api.md; Faz 8 changes: docs/work-items.md → 9

/** All: every project; Mine: projects the user owns or has a work item or open issue in. */
export type DashboardScope = 'All' | 'Mine';

export interface DashboardProject {
  id: number;
  code: string;
  name: string;
}

export interface FinishedThisYear {
  closed: number;
  lost: number;
  rejected: number;
  redirected: number;
}

export interface DashboardSummary {
  /** Değerlendirmede. */
  waitingRequests: number;
  /** Planlandı and Devam Ediyor. */
  activeProjects: number;
  /** Work items the user is assigned to that are not finished. */
  myOpenWorkItems: number;
  overdueOpenIssues: number;
  overdueProjects: number;
  finishedThisYear: FinishedThisYear;
  /** Open high risks (score 15+) on active projects. */
  highRisks: number;
}

/** How many of the counted projects are in a status; every status, empty ones too. */
export interface ProjectStatusCount {
  status: ProjectStatus;
  count: number;
}

/** Work items of the open projects, by status category. */
export interface WorkItemCategoryCounts {
  waiting: number;
  notStarted: number;
  started: number;
  completed: number;
  canceled: number;
}

/** The first rows of a list (at most 10) and how many there are in total. */
export interface DashboardList<T> {
  totalCount: number;
  items: T[];
}

/** A work item the user is assigned to and that is not finished. */
export interface DashboardWorkItem {
  project: DashboardProject;
  id: number;
  code: string;
  title: string;
  status: WorkItemStatus;
  priority: WorkItemPriority;
  /** Date only, e.g. "2026-11-12". */
  dueDate: string | null;
  isOverdue: boolean;
  /** Waits for items that are not finished yet. */
  isBlocked: boolean;
}

export interface DashboardOpenIssue {
  project: DashboardProject;
  id: number;
  code: string;
  type: OpenIssueType;
  title: string;
  owner: Owner;
  /** Date only, e.g. "2026-11-12". */
  dueDate: string | null;
  status: OpenIssueStatus;
  isOverdue: boolean;
}

/** A work item that moved to another status. */
export interface RecentActivity {
  project: DashboardProject;
  workItemId: number;
  code: string;
  title: string;
  /** The new status. */
  status: WorkItemStatus;
  performedBy: UserSummary;
  /** UTC date and time. */
  performedAt: string;
}

/** A risk that is not closed and whose score is high (15 or more). */
export interface HighRisk {
  project: DashboardProject;
  id: number;
  code: string;
  title: string;
  probability: number;
  impact: number;
  score: number;
  status: RiskStatus;
  owner: UserSummary;
}

/** Open records by applied level; notSet: no level applied yet. */
export interface LevelCounts {
  level1: number;
  level2: number;
  level3: number;
  notSet: number;
}

/** An external request under review and its customer fit survey; rating stays null until every question is answered. */
export interface AcceptanceQueueItem {
  project: DashboardProject;
  /** 0–100. */
  score: number;
  rating: CustomerFitRating | null;
  answeredCount: number;
  questionCount: number;
  /** UTC date and time. */
  waitingSince: string;
}

/** GET /api/v1/dashboard */
export interface Dashboard {
  scope: DashboardScope;
  summary: DashboardSummary;
  statuses: ProjectStatusCount[];
  workItems: WorkItemCategoryCounts;
  myWorkItems: DashboardList<DashboardWorkItem>;
  myOpenIssues: DashboardList<DashboardOpenIssue>;
  /** Faz 5 · F2: mine, not closed, due from today to Sunday. */
  myOpenIssuesDueThisWeek: DashboardList<DashboardOpenIssue>;
  overdueOpenIssues: DashboardList<DashboardOpenIssue>;
  recentActivity: RecentActivity[];
  highRisks: DashboardList<HighRisk>;
  levels: LevelCounts;
  acceptanceQueue: DashboardList<AcceptanceQueueItem>;
  /** Faz 5 · F2: every active user, the busiest first; the same whatever the scope. */
  teamWorkload: TeamMemberWorkload[];
}

/** One team member's open issues and work items on open records (shared with the person profile, F9). */
export interface TeamMemberWorkload {
  user: UserSummary;
  permissions: Permission[];
  openIssues: number;
  overdueOpenIssues: number;
  openWorkItems: number;
  overdueWorkItems: number;
}
