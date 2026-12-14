export type AutomationKind = 'RequestTriage' | 'MeetingActions';
export type AutomationRunStatus = 'Pending' | 'Done' | 'Failed';
export type AutomationRunResolution = 'Applied' | 'Dismissed';

/** One automation of the fixed catalog with the company's switch and this month's counts (docs/automations.md → 5). */
export interface Automation {
  kind: AutomationKind;
  name: string;
  description: string;
  trigger: string;
  does: string[];
  never: string[];
  isEnabled: boolean;
  monthRunCount: number;
  monthTokens: number;
  lastRunAt: string | null;
}

/** GET /automations */
export interface AutomationList {
  aiAvailable: boolean;
  aiUnavailableReason: string | null;
  canEdit: boolean;
  items: Automation[];
}

export interface AutomationRecord {
  id: number;
  code: string;
  name: string;
}

/** GET /automations/runs */
export interface AutomationRun {
  id: number;
  kind: AutomationKind;
  status: AutomationRunStatus;
  project: AutomationRecord;
  meeting: AutomationRecord | null;
  summary: string | null;
  lastError: string | null;
  resolution: AutomationRunResolution | null;
  modelName: string | null;
  createdAt: string;
  completedAt: string | null;
}

export const AUTOMATION_KIND_LABELS: Record<AutomationKind, string> = {
  RequestTriage: 'Talep ön değerlendirmesi',
  MeetingActions: 'Tutanaktan öneri',
};

export const AUTOMATION_RUN_STATUS_LABELS: Record<AutomationRunStatus, string> = {
  Pending: 'Sırada',
  Done: 'Tamamlandı',
  Failed: 'Başarısız',
};

export const AUTOMATION_RESOLUTION_LABELS: Record<AutomationRunResolution, string> = {
  Applied: 'Uygulandı',
  Dismissed: 'Kapatıldı',
};
