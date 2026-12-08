namespace Isdlc.Domain.Projects;

public enum RequestSource
{
    Internal,
    External,

    /// <summary>
    /// Group companies / related parties (İlişkili şirket). The question bank's third subcategory;
    /// not an option on the company's request form, so the request form does not offer it.
    /// </summary>
    Affiliated,
}

/// <summary>Öncelik: Düşük, Normal, Yüksek, Acil. Asked on the request form; Normal unless chosen.</summary>
public enum ProjectPriority
{
    Low,
    Medium,
    High,
    Urgent,
}

/// <summary>Talebin türü, asked on the request form: Emin değilim, Hata, Tartışma, Özellik.</summary>
public enum RequestType
{
    Unsure,
    Bug,
    Discussion,
    Feature,
}

public enum ProjectStatus
{
    Active,
    Closed,
    Rejected,
    Lost,
    Redirected,

    /// <summary>
    /// Ertelendi: put on hold with the Talep Ret / Erteleme Formu (Onay). Takes no records until it is taken back
    /// (ProjectStatusRules).
    /// </summary>
    Postponed,

    /// <summary>Değerlendirmede (Faz 8, karar 17): the request is being evaluated; a new record starts here.</summary>
    UnderReview,

    /// <summary>Planlandı (Faz 8, karar 17a): accepted, work has not started.</summary>
    Planned,
}

/// <summary>What the record is (Faz 8, karar 16); replaces the flow's use. An add-on is a Request with a parent project.</summary>
public enum ProjectKind
{
    /// <summary>Talep / proje (ek geliştirme dahil).</summary>
    Request,

    /// <summary>Süreç iyileştirme önerisi (SI-001), with its ProcessImprovement.</summary>
    Improvement,
}

/// <summary>
/// The category of a project status (Faz 8, karar 17a): lists, tabs and counts look at it. Derived, never stored.
/// Rules: docs/work-items.md → Projenin durumu.
/// </summary>
public enum ProjectStatusCategory
{
    /// <summary>Bekliyor: Değerlendirmede.</summary>
    Waiting,

    /// <summary>Planlandı: Planlandı, Ertelendi.</summary>
    Planned,

    /// <summary>Başladı: Devam Ediyor.</summary>
    Started,

    /// <summary>Tamamlandı.</summary>
    Completed,

    /// <summary>İptal: Reddedildi, Kaybedildi, Yönlendirildi.</summary>
    Canceled,
}
