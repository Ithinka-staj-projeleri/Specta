import { PROJECT_STATUS_LABELS } from '../../shared/models/project-status';
import { MEETING_TYPE_LABELS } from '../meetings/models/meeting';
import { OPEN_ISSUE_STATUS_LABELS, OPEN_ISSUE_TYPE_LABELS } from '../open-issues/models/open-issue';
import {
    PROJECT_PRIORITY_LABELS, REQUEST_TYPE_LABELS,
} from '../projects/project-labels';
import {
    REQUIREMENT_PRIORITY_LABELS, REQUIREMENT_STATUS_LABELS,
} from '../requirements/models/requirement';
import { RISK_STATUS_LABELS } from '../risks/models/risk';
import { REQUEST_DECISION_LABELS } from '../projects/request-decisions/request-decision';
import { WORK_ITEM_PRIORITY_LABELS, WORK_ITEM_STATUS_LABELS } from '../work-items/models/work-item';
import { AuditAction, AuditEntityType } from './models/audit-log';

// Turkish text for the audit log. The API sends C# names (entity, field, enum value); the screen shows these.
// When a module adds a field, its label goes here; an unknown field is shown with its C# name.

/** The Documents module was removed in Faz 8 (B8); its old records still appear in the history. */
const DOCUMENT_STATUS_LABELS: Record<string, string> = {
    NotStarted: 'Başlanmadı', InProgress: 'Hazırlanıyor', InReview: 'İncelemede', Approved: 'Onaylandı',
    NotRequired: 'Gerekmiyor',
};

export const AUDIT_ENTITY_LABELS: Record<AuditEntityType, string> = {
    Project: 'Proje',
    OpenIssue: 'Açık konu',
    Meeting: 'Toplantı tutanağı',
    Requirement: 'Gereksinim',
    ProjectDocument: 'Doküman',
    Risk: 'Risk',
    ProjectAssessment: 'Seviye & Kabul (eski form)',
    WorkItem: 'Görev',
    Milestone: 'Aşama',
};

/**
 * Records that appear only in some projects' history, so they are named here but not offered as a filter on every
 * project. ProcessImprovement: a proposal's fields before RemoveProcessImprovements.
 */
const OTHER_ENTITY_LABELS: Record<string, string> = {
    ProcessImprovement: 'Süreç iyileştirme önerisi',
    RequestDecision: 'Talep ret / erteleme formu',
    // A work item's link rows (Faz 8); the work item's panel words them itself.
    WorkItemAssignee: 'Görev sorumlusu',
    // The project's people (Atananlar).
    ProjectAssignee: 'Atanan kişi',
    WorkItemLabel: 'Görev etiketi',
    WorkItemDependency: 'Bekleme bağlantısı',
    Attachment: 'Görev belgesi',
};

const OTHER_FIELD_LABELS: Record<string, Record<string, string>> = {
    WorkItemAssignee: { WorkItemId: 'Görev', UserId: 'Sorumlu' },
    ProjectAssignee: { UserId: 'Atanan' },
    WorkItemLabel: { WorkItemId: 'Görev', LabelId: 'Etiket' },
    WorkItemDependency: { WorkItemId: 'Bekleyen görev', WaitsForId: 'Beklenen görev' },
    Attachment: {
        WorkItemId: 'Görev',
        FileName: 'Dosya adı',
        ContentType: 'Dosya türü',
        SizeBytes: 'Boyut (bayt)',
        RemovedAt: 'Kaldırılma zamanı',
        RemovedById: 'Kaldıran',
    },
    RequestDecision: {
        Decision: 'Karar',
        DecisionDate: 'Karar tarihi',
        DecidedBy: 'Kararı veren',
        Reasons: 'Gerekçe kategorisi',
        ReasonOther: 'Diğer gerekçe',
        Explanation: 'Gerekçe açıklaması',
        ReevaluationDate: 'Yeniden değerlendirme tarihi',
    },
    ProcessImprovement: {
        Source: 'Kaynak',
        AffectedProcess: 'Etkilediği süreç',
        ProposedSolution: 'Çözüm fikri',
        SuggestedBy: 'Öneriyi getiren',
        Impact: 'Etki',
        Frequency: 'Uygulama sıklığı',
        Ease: 'Uygulama kolaylığı',
        CurrentState: 'Mevcut durum',
        RootCause: 'Kök neden',
        Solution: 'Çözüm',
        PilotPlan: 'Pilot planı',
        PilotTarget: 'Pilot hedefi',
        CostBenefit: 'Fayda / maliyet',
        PilotActual: 'Gerçekleşen',
        PilotFeedback: 'Pilot geri bildirimi',
        PilotResult: 'Pilot sonucu',
        PilotDecision: 'Pilot kararı',
    },
};

const OTHER_VALUE_LABELS: Record<string, Record<string, Record<string, string>>> = {
    // Before RemoveProcessImprovements; their old changes stay in the history.
    ProcessImprovement: {
        Source: {
            Retrospective: 'Proje kapanışı / retrospektif', DefectOrComplaint: 'Hata, sapma, müşteri şikâyeti',
            EmployeeSuggestion: 'Çalışan önerisi', ManagementGoal: 'Yönetim hedefi',
        },
        PilotResult: { Met: 'Karşılandı', PartiallyMet: 'Kısmen karşılandı', NotMet: 'Karşılanmadı' },
    },
    RequestDecision: { Decision: REQUEST_DECISION_LABELS },
};

export const AUDIT_ACTION_LABELS: Record<AuditAction, string> = {
    Created: 'oluşturuldu',
    Updated: 'güncellendi',
    Deleted: 'silindi',
};

const FIELD_LABELS: Record<AuditEntityType, Record<string, string>> = {
    Project: {
        Code: 'Proje No',
        Name: 'Başlık',
        Description: 'Açıklama',
        Type: 'Tür',
        Source: 'Talep kaynağı',
        RequestChannel: 'Talep kanalı',
        RequestType: 'Talep türü',
        CustomerName: 'Talep sahibi (firma / birim)',
        RequesterName: 'Talebi ileten kişi',
        RequesterContact: 'İletişim',
        Notes: 'Notlar',
        // Removed in Faz 8 (B8, the flow); kept so the history of older projects still reads in Turkish.
        RequiresOffer: 'Teklif hazırlanacak',
        // Removed in Faz 8 (karar 15e); kept so the history of older projects still reads in Turkish.
        RequiresNda: 'Gizlilik sözleşmesi (NDA)',
        // Ek geliştirme was removed (RemoveAddOns); kept so the history of older projects still reads in Turkish.
        ParentProjectId: 'Ait olduğu proje (ek geliştirme)',
        CustomValues: 'Şirkete özel bilgiler',
        // The project's people before Atananlar (ProjectAssignee) took their place; older history still has them.
        OwnerId: 'Sorumlu',
        BusinessAnalystId: 'Sorumlu',
        ProjectManagerId: 'Sorumlu',
        // Removed with the Assessment module; older history still has them.
        Level: 'Seviye',
        ResearchDays: 'Araştırma süresi (gün)',
        Priority: 'Öncelik',
        Status: 'Durum',
        CurrentStepId: 'Mevcut adım',
        RequestDate: 'Talep tarihi',
        // Records written before the field was renamed (Faz 4, D1).
        StartDate: 'Talep tarihi',
        DueDate: 'Hedef bitiş tarihi',
    },
    OpenIssue: {
        Code: 'Kod',
        Type: 'Kayıt türü',
        Title: 'Konu',
        Description: 'Açıklama',
        OwnerUserId: 'Sorumlu',
        OwnerName: 'Sorumlu',
        DueDate: 'Termin',
        Status: 'Durum',
        ClosedAt: 'Kapanma zamanı',
        SourceMeetingId: 'Tutanak',
    },
    Meeting: {
        Code: 'Kod',
        Type: 'Toplantı türü',
        Date: 'Tarih',
        Participants: 'Katılımcılar',
        Agenda: 'Gündem',
        RecordedById: 'Tutanağı yazan',
        Summary: 'Toplantı özeti',
        CompletedStages: 'Tamamlanan aşamalar',
        OngoingStages: 'Devam eden aşamalar',
        NextSteps: 'Sonraki adımlar',
        ReturnDate: 'Dönüş tarihi',
        PlannedActivities: 'Planlanan aktiviteler',
        CompletedActivities: 'Yapılan aktiviteler',
    },
    Requirement: {
        Code: 'Kod',
        Type: 'Gereksinim türü',
        TypeId: 'Gereksinim türü',
        Title: 'Başlık',
        Description: 'Açıklama',
        AcceptanceCriteria: 'Kabul ölçütleri',
        Priority: 'Öncelik',
        Status: 'Durum',
    },
    ProjectDocument: {
        DocumentTypeId: 'Doküman',
        Status: 'Durum',
        Note: 'Not',
        Link: 'Bağlantı',
    },
    Risk: {
        Code: 'Kod',
        Title: 'Risk tanımı',
        Description: 'Açıklama',
        Category: 'Kategori',
        CategoryId: 'Kategori',
        Probability: 'Olasılık',
        Impact: 'Etki',
        Mitigation: 'Önleyici aksiyon',
        OwnerUserId: 'Sorumlu',
        IsSharedWithRequester: 'Talep Sahibi ile paylaşılır',
        Status: 'Durum',
    },
    ProjectAssessment: {
        Effort: 'Tahmini efor',
        ScreensAndModules: 'Modül / ekran sayısı',
        Integrations: 'Dış sistem entegrasyonu',
        UserRoles: 'Kullanıcı rolü ve kitlesi',
        DataSensitivity: 'Veri hassasiyeti (KVKK)',
        HardwareDependency: 'Donanım / cihaz bağımlılığı',
        StrategicFit: 'Stratejik uyum',
        CommercialValue: 'Ticari değer',
        TechnicalFeasibility: 'Teknik uygulanabilirlik',
        ResourceAndSchedule: 'Kaynak ve takvim uygunluğu',
        CustomerFit: 'Müşteri uygunluğu',
        RiskLevel: 'Risk düzeyi',
    },
    WorkItem: {
        Code: 'Kod',
        Title: 'Başlık',
        Description: 'Açıklama',
        Status: 'Durum',
        Priority: 'Öncelik',
        DueDate: 'Termin',
        MilestoneId: 'Aşama',
        RequirementId: 'Gereksinim',
        SortOrder: 'Sıra',
        RequiresApproval: 'Onay gerekir',
        CompletedAt: 'Tamamlanma zamanı',
        CanceledAt: 'İptal zamanı',
    },
    Milestone: {
        Name: 'Aşama adı',
        Description: 'Açıklama',
        TargetDate: 'Hedef tarih',
        SortOrder: 'Sıra',
        IsActive: 'Aktif',
    },
};

/** Enum fields and their Turkish value names, per entity. */
const VALUE_LABELS: Partial<Record<AuditEntityType, Record<string, Record<string, string>>>> = {
    Project: {
        Type: REQUEST_TYPE_LABELS,
        // Fields removed from the request form (SimplifyRequestForm, RemoveQuestionBank); their old changes stay in the history.
        Source: { Internal: 'Kurum içi', External: 'Dış (müşteri)', Affiliated: 'İlişkili şirket' },
        RequestChannel: {
            Email: 'E-posta', Phone: 'Telefon', Meeting: 'Toplantı', Other: 'Diğer', Written: 'Yazılı', Verbal: 'Sözlü',
        },
        RequestType: {
            NewProject: 'Yeni yazılım projesi', AdditionalModule: 'Ek geliştirme', CompanyProduct: 'Şirket ürünü',
            Support: 'Destek',
        },
        Priority: PROJECT_PRIORITY_LABELS,
        // Kaybedildi / Yönlendirildi: removed statuses, kept for old history entries (RemoveLostAndRedirectedStatuses).
        Status: { ...PROJECT_STATUS_LABELS, Lost: 'Kaybedildi', Redirected: 'Yönlendirildi' },
    },
    OpenIssue: { Type: OPEN_ISSUE_TYPE_LABELS, Status: OPEN_ISSUE_STATUS_LABELS },
    Meeting: {
        Type: {
            ...MEETING_TYPE_LABELS,
            // Types before RemoveFormSpecificFields; their old changes stay in the history.
            RequestInterview: 'Talep Görüşmesi', AnalysisSession: 'Analiz Oturumu', KickOff: 'Proje Başlangıç (Kick-off)',
            Review: 'Gözden Geçirme', CustomerVisit: 'Müşteri Ziyareti', Handover: 'Devir Görüşmesi',
            ProjectEvaluation: 'Proje Değerlendirme',
        },
    },
    Requirement: {
        // The fixed types before AddRequirementTypes; their old changes stay in the history. TypeId shows the type's name.
        Type: { Business: 'İş gereksinimi', Functional: 'Fonksiyonel', NonFunctional: 'Fonksiyonel olmayan' },
        Priority: REQUIREMENT_PRIORITY_LABELS, Status: REQUIREMENT_STATUS_LABELS },
    ProjectDocument: { Status: DOCUMENT_STATUS_LABELS },
    Risk: {
        // The fixed categories before AddRiskCategories; their old changes stay in the history. CategoryId shows the name.
        Category: {
            Technical: 'Teknik', Scope: 'Kapsam', Stakeholder: 'Paydaş', Schedule: 'Takvim', Cost: 'Maliyet', Data: 'Veri',
            SecurityPrivacy: 'Güvenlik / Gizlilik', Supplier: 'Tedarikçi',
        },
        Status: RISK_STATUS_LABELS },
    WorkItem: { Status: WORK_ITEM_STATUS_LABELS, Priority: WORK_ITEM_PRIORITY_LABELS },
};

export function entityLabel(entityType: string): string {
    return AUDIT_ENTITY_LABELS[entityType as AuditEntityType] ?? OTHER_ENTITY_LABELS[entityType] ?? entityType;
}

export function fieldLabel(entityType: string, field: string): string {
    return FIELD_LABELS[entityType as AuditEntityType]?.[field] ?? OTHER_FIELD_LABELS[entityType]?.[field] ?? field;
}

const DATE_ONLY = /^(\d{4})-(\d{2})-(\d{2})$/;
const DATE_TIME = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/;

/** A value as people read it: enum names in Turkish, dates as 12.11.2026, yes / no, "—" for empty. */
export function displayValue(entityType: string, field: string, value: string | null): string {
    if (value === null || value === '') {
        return '—';
    }

    const enumLabel = VALUE_LABELS[entityType as AuditEntityType]?.[field]?.[value] ?? OTHER_VALUE_LABELS[entityType]?.[field]?.[value];
    if (enumLabel) {
        return enumLabel;
    }

    if (value === 'true') return 'Evet';
    if (value === 'false') return 'Hayır';

    const reasons = reasonsOf(entityType, field, value);
    if (reasons !== null) {
        return reasons;
    }

    const people = participantsOf(entityType, field, value);
    if (people !== null) {
        return people;
    }

    const dateOnly = DATE_ONLY.exec(value);
    if (dateOnly) {
        return `${dateOnly[3]}.${dateOnly[2]}.${dateOnly[1]}`;
    }

    if (DATE_TIME.test(value)) {
        // Stored in UTC; shown in the user's time zone.
        const iso = /[zZ]|[+-]\d{2}:\d{2}$/.test(value) ? value : value + 'Z';
        return new Date(iso).toLocaleString('tr-TR');
    }

    return value;
}

/**
 * Minutes' participants are stored as a JSON list: [{"Name":"Elif Yılmaz","Role":"İş Analisti"}].
 * Shown as "Elif Yılmaz (İş Analisti), Can Öztürk"; older minutes kept plain text, which is shown as it is.
 */
/** Reason categories of decisions before RemoveFormSpecificFields; their old changes stay in the history. */
const DECISION_REASON_LABELS: Record<string, string> = {
    StrategicMisfit: 'Stratejik uyumsuzluk', InsufficientValue: 'Yetersiz iş değeri / fayda', BudgetConstraint: 'Bütçe kısıtı',
    CapacityShortage: 'Kaynak / kapasite yetersizliği', TechnicalInfeasibility: 'Teknik uygulanabilirlik',
    LegalNonCompliance: 'Yasal / mevzuat uyumu', UnacceptableRisk: 'Kabul edilemez risk', Prioritization: 'Önceliklendirme',
    InsufficientInformation: 'Yetersiz / belirsiz talep bilgisi', Other: 'Diğer',
};

/** A decision's reasons were stored as a list of names: ["BudgetConstraint","Prioritization"]. */
function reasonsOf(entityType: string, field: string, value: string): string | null {
    if (entityType !== 'RequestDecision' || field !== 'Reasons' || !value.startsWith('[')) {
        return null;
    }

    try {
        const list = JSON.parse(value) as string[];
        return list.map(reason => DECISION_REASON_LABELS[reason] ?? reason).join(', ');
    } catch {
        return null;
    }
}

function participantsOf(entityType: string, field: string, value: string): string | null {
    if (entityType !== 'Meeting' || field !== 'Participants' || !value.startsWith('[')) {
        return null;
    }

    try {
        const list = JSON.parse(value) as Record<string, string | null>[];
        return list
            .map(p => {
                const name = p['Name'] ?? p['name'] ?? '';
                const role = p['Role'] ?? p['role'];
                return role ? `${name} (${role})` : name;
            })
            .join(', ');
    } catch {
        return null;
    }
}
