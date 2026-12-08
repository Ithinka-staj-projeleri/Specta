import { UserSummary } from '../../../shared/models/user-summary';
import { OpenIssueListItem } from '../../open-issues/models/open-issue';

export type MeetingType = 'General' | 'Customer' | 'Internal' | 'Status';

export const MEETING_TYPE_LABELS: Record<MeetingType, string> = {
    General: 'Genel Toplantı',
    Customer: 'Müşteri Toplantısı',
    Internal: 'İç Toplantı',
    Status: 'Durum Toplantısı',
};

/** Someone at the meeting; role is free text (role, unit or company). */
export interface MeetingParticipant {
    name: string;
    role: string | null;
}

/** A row of GET /api/v1/projects/{projectId}/meetings (newest first). */
export interface MeetingListItem {
    id: number;
    code: string;
    type: MeetingType;
    date: string;
    /** "Elif Yılmaz, Can Öztürk" */
    participantNames: string;
    decisionCount: number;
    actionCount: number;
    openActionCount: number;
}

/** The minutes; decisions and actions are open issues, shown with their current status. */
export interface Meeting {
    id: number;
    projectId: number;
    code: string;
    type: MeetingType;
    date: string;
    recordedBy: UserSummary;
    participants: MeetingParticipant[];
    agenda: string;
    summary: string | null;
    nextSteps: string | null;
    decisions: OpenIssueListItem[];
    actions: OpenIssueListItem[];
    createdBy: UserSummary;
    createdAt: string;
    updatedAt: string | null;
}

/** PUT body: the minutes only. Decisions and actions are managed on the Open Issues screen. */
export interface UpdateMeeting {
    type: MeetingType;
    date: string;
    recordedByUserId: number;
    participants: MeetingParticipant[];
    agenda: string;
    summary: string | null;
    nextSteps: string | null;
}

/** An action of new minutes. Send exactly one of ownerUserId and ownerName. */
export interface MeetingAction {
    title: string;
    ownerUserId: number | null;
    ownerName: string | null;
    dueDate: string | null;
}

/** POST body: the decisions and actions become open issues of the project. */
export interface CreateMeeting extends UpdateMeeting {
    decisions: string[];
    actions: MeetingAction[];
}
