# Veri Modeli

Veritabanındaki entity'ler: kullanıcılar ve yetkiler, projeler, görevler (Faz 8), proje kayıtları, soru bankası,
bildirimler ve şirketler. Kurallar ve uç noktalar her modülün kendi belgesindedir; burada yalnızca veri modeli.

Faz 8 ile akış tabloları (`ProcessFlow`, `ProcessStage`, `ProcessStep`, `ProcessStepJump`, `StepRecord`) ve doküman takibi
(`DocumentType`, `ProjectDocument`) **kaldırıldı** (B8); projedeki iş aşama ve görevlerle izlenir
([work-items.md](work-items.md)). Şirketler (Faz 6): `Tenant` ve bütün tablolarda `TenantId`
(kurallar [multi-tenancy.md](multi-tenancy.md)).

İsimlendirme AGENTS.md'ye uyar: entity tekil, tablo çoğul; `?` alanın boş bırakılabileceğini (nullable) gösterir.

## Genel bakış

```
Tenant       1 ──── * (her tablo)         (Faz 6: TenantId; Tenants tablosunun kendisi hariç)
Tenant       1 ──── * User                (Platform Yöneticisinde TenantId boş)
User         1 ──── * UserPermission      (Faz 7 · A2: kullanıcının yetkileri)
Project      1 ──── * ProjectAssignee     (Atananlar; UserId → User)
Project      1 ──── * Project             (ParentProjectId: ek geliştirme)
Project      1 ──── * RequestDecision     (Talep Ret / Erteleme Formu)
Project      1 ──── * Milestone           (Faz 8: aşama)
Project      1 ──── * WorkItem * ──── 0..1 Milestone   (Faz 8: görev; aşamasız durabilir)
WorkItem     1 ──── * WorkItemAssignee * ── 1 User     (sorumlular)
WorkItem     1 ──── * WorkItemLabel * ───── 1 Label    (etiketler; Label şirketindir)
WorkItem     1 ──── * WorkItemDependency * ─ 1 WorkItem (WaitsForId: beklenen görev)
WorkItem     1 ──── * Attachment          (görev eki; dosyası IFileStorage'da)
Project      1 ──── * OpenIssue
Project      1 ──── * Meeting
Meeting      1 ──── * OpenIssue           (SourceMeetingId: tutanaktan aktarılan karar ve aksiyonlar)
User         1 ──── * OpenIssue           (OwnerUserId: sorumlu ekip üyesi)
Project      1 ──── * Requirement
Project      1 ──── * Risk
User         1 ──── * Risk                (OwnerUserId: sorumlu ekip üyesi)
User         1 ──── * Notification        (UserId: alıcı)
Project      1 ──── * Notification        (bildirimin ilgili olduğu proje)
Tenant       1 ──── * ProjectTemplate     (Faz 8: aşama ve görev listesi, tek JSON kolonu)
```

- **Ana veri:** soru setleri (`QuestionSet`, `Question`, `QuestionOption`). Ithinka'nınkiler `Seed/question-sets`
  dosyalarındandır; yeni şirket boş başlar (Faz 8 · B8).
- **Şirket ayarı:** `Label`, `ProjectTemplate`, `CustomField`, `UserPermission`. Şirket yöneticisi girer; denetim kaydına yazılmaz.
- **İşlem verisi:** `User`, `Project`, `RequestDecision`, `Milestone`, `WorkItem` ve ilişkileri, `Attachment`, `OpenIssue`,
  `Meeting`, `Requirement`, `Risk`, `Questionnaire`, `Notification`. Uygulama kullanıldıkça oluşur.

## Ortak temel sınıf: `AuditableEntity`

İşlem verisi ve şirket ayarı tutan entity'ler (`Project`, görevler, proje kayıtları, `Label`…; `User` hariç) bu sınıftan türer.
Alanları denetim kaydı altyapısı `SaveChanges` sırasında otomatik doldurur; kodda elle atanmaz.

| Alan | Tür | Not |
| --- | --- | --- |
| `CreatedAt` | DateTime (UTC) | |
| `CreatedById` | int (FK → User) | |
| `UpdatedAt` | DateTime? (UTC) | |
| `UpdatedById` | int? (FK → User) | |

## İşlem verisi

### `User`

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `TenantId` | int? (FK → Tenant) | *Faz 6.* Kullanıcının şirketi. Yalnızca Platform Yöneticisinde boştur; bu yüzden `User` `ITenantOwned` değildir |
| `FullName` | string | |
| `Email` | string | Bütün şirketlerde benzersiz (giriş kimliği; sonradan değişmez) |
| `PasswordHash` | string | `Identity` modülünde kullanılır |
| `IsActive` | bool | Kullanıcı silinmez, pasife alınır |
| `IsPlatformAdmin` | bool | *Faz 7 · A2* (eski `Role = PlatformAdmin`). Platform Yöneticisi: şirket açar ve pasife alır; şirketi (`TenantId`) ve yetkisi yoktur, şirketlerin kayıtlarını görmez. Yalnızca yapılandırmayla açılır |
| `IsTenantAdmin` | bool | *Faz 6.* Şirket Yöneticisi işareti: kendi şirketinin kullanıcılarını, talep alanlarını ve ayarlarını yönetir; bütün yetkilere sahiptir (`UserPermissions` kutuları işaret kaldırılınca geçerli olur). Platform Yöneticisinde hep `false` |
| `MustChangePassword` | bool | *Faz 6.* Geçici parolayla açıldı; parolasını değiştirene kadar başka hiçbir istek çalışmaz (403) |
| `Expertise` | string? | *Faz 5 · F9.* Uzmanlık alanları, virgülle ayrılmış; en fazla 300 karakter. Kişi kendisi düzenler |
| `WorkingNote` | string? | *Faz 5 · F9.* "Benimle nasıl çalışılır" notu; en fazla 1000 karakter. Kişi kendisi düzenler |
| `CreatedAt` | DateTime (UTC) | |

Faz 7 · A2'de `Role` kolonu kalktı; migration her kullanıcıya eski unvanının yetkisini verdi (ör. İş Analisti → `Analysis`).

### `UserPermission` — kullanıcının yetkileri (Faz 7 · A2)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `TenantId` | int (FK → Tenant) | Kullanıcının şirketi |
| `UserId` | int (FK → User) | |
| `Permission` | `Permission` | |

- `(UserId, Permission)` benzersizdir. Kullanıcının sıfır ya da daha fazla yetkisi olur; yetkisiz kullanıcı yetki istemeyen
  bütün işleri yapar (görev, risk, açık konu, tutanak, gereksinim, formlar, panel, arama, yapay zekâ). Hangi işin hangi
  yetkiyi istediği: [work-items.md](work-items.md) → 3.7.
- Ayardır, işlem verisi değildir: `User` gibi denetim kaydına yazılmaz. Geri alınan yetkinin satırı silinir.
- Yetkiler token'a yazılmaz; servis gerektiğinde buradan okur, değişiklik bir sonraki istekte geçerlidir.

### `Project` — talep ve proje aynı kayıttır

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `Code` | string | Proje No: düz sıra numarası, metin olarak ("14"); talep ve projelerde en büyük numara + 1, otomatik verilir, yıl değişince sıfırlanmaz. Süreç iyileştirmede `SI-001`, ek geliştirmede `14 / EG-01` |
| `Name` | string | Başlık |
| `Description` | string | En fazla 4000; formda isteğe bağlı (boşsa boş metin) |
| `Type` | `RequestType` | Tür: `Unsure` (Emin değilim), `Bug` (Hata), `Discussion` (Tartışma), `Feature` (Özellik) |
| `Source` | `RequestSource` | İç / dış talep; formda yok (yeni talep `Internal`), yalnızca soru bankası kullanır (formların alt kategorisi) |
| `Priority` | `ProjectPriority`? | Öncelik: `Low` (Düşük), `Medium` (Normal), `High` (Yüksek), `Urgent` (Acil). Talep formunda sorulur; yalnızca süreç iyileştirme önerisinde boş |
| `Status` | `ProjectStatus` | Faz 8: yeni kayıt `UnderReview`; elle değiştirilir, kuralları `ProjectStatusRules` ([work-items.md](work-items.md) → 3.4) |
| `Kind` | `ProjectKind` | Faz 8 (karar 16). `Request` (talep / proje, ek geliştirme dahil) ya da `Improvement` (süreç iyileştirme önerisi); açılırken verilir, sonra değişmez |
| `ParentProjectId` | int? (FK → Project) | Faz 4 (D3). Ek geliştirmenin ait olduğu yeni yazılım projesi; diğer kayıtlarda boş. Doluysa `Code`'u `14 / EG-01` biçimindedir. Sonra değişmez |
| `DueDate` | DateOnly? | |
| `CustomValues` | string? (JSON) | Faz 7 · A6. Şirkete özel alanların değerleri, alan anahtarına göre: `{"butce-onayli":true}`. Değer yoksa boş; pasif alanın değeri saklı kalır. Denetim kaydına tek alan olarak yazılır (bkz. `CustomField`) |
| `RowVersion` | byte[] | EF Core eşzamanlılık belirteci (SQL Server `rowversion`): aynı anda kaydedilen değişikliğin ikincisi 409 alır |

**`ProjectAssignee`** (Atananlar, 8 Aralık 2026): `Id`, `ProjectId`, `UserId`; `(ProjectId, UserId)` benzersiz. Projenin sıfır ya
da daha fazla atananı; şirketin aktif kullanıcısı, yetki aranmaz. Kişi çıkarılınca satır silinir, denetim kaydı ikisini de tutar.
Eski tek sorumlu `OwnerId` (`ReplaceProjectPeopleWithOwner`'da iş analisti ve proje yöneticisinin yerine gelmişti)
`ReplaceProjectOwnerWithAssignees` ile projenin tek atananı oldu.
| + `AuditableEntity` alanları | | |

Faz 8 · B8'de kalkan alanlar: `ProcessFlowId`, `CurrentStepId`, `RequiresOffer` (karar 14, 15d) ve `RequiresNda` (15e).
`SimplifyRequestForm`'da kalkan alanlar (talep formu her şirkette aynı olsun diye): `RequestChannel`, `RequestChannelOther`,
`RequestType`, `CustomerName`, `RequesterName`, `RequesterContact`, `Notes`, `RequestDate`. Talep sahibi, talebi ileten ve notlar
migration'da açıklamanın sonuna eklendi; şirket bu bilgileri isterse Talep Alanları'ndan kendi alanını açar.

### `RequestDecision` — Talep Ret / Erteleme Formu (Faz 4 · D2)

Şirketin formu (ISDLC-Form-Analiz-007). Kaydedilince projenin durumu `Rejected` ya da `Postponed` olur (yalnızca Onay
yetkisiyle); form sonradan değişmez. Kurallar: [work-items.md](work-items.md) → 4.7.

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project) | |
| `Decision` | `RequestDecisionKind` | `Reject` (Ret), `Postpone` (Erteleme) |
| `DecisionDate` | DateOnly | Karar tarihi |
| `DecidedBy` | string | Kararı veren kişi ya da kurul (serbest metin), en fazla 200 |
| `Reasons` | `DecisionReason` listesi | Bir veya daha fazla gerekçe kategorisi; JSON listesi olarak saklanır (`["BudgetConstraint"]`), en fazla 500 |
| `ReasonOther` | string? | "Diğer" seçildiyse açıklaması, en fazla 200 |
| `Explanation` | string | Gerekçe açıklaması, en fazla 2000 |
| `ReevaluationDate` | DateOnly? | Yeniden değerlendirme tarihi; yalnızca ertelemede |
| + `AuditableEntity` alanları | | |

### `AuditLog` — proje verisindeki her değişiklik

`IAudited` arayüzünü taşıyan entity'ler kaydedilirken otomatik yazılır; kodda elle eklenmez. Değiştirilmez ve silinmez.

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | long | |
| `EntityName` | string | "Project", "Risk" |
| `EntityId` | int | Değişen kaydın `Id`'si |
| `ProjectId` | int? (FK → Project) | `Project` için kendi `Id`'si; `IProjectRecord` kayıtlarında bağlı olduğu proje |
| `Action` | `AuditAction` | |
| `Changes` | string (JSON) | Değişen alanlar: `{"Status": {"old": "Active", "new": "Lost"}}` |
| `UserId` | int (FK → User) | Kaydın `CreatedById` / `UpdatedById` alanından |
| `CreatedAt` | DateTime (UTC) | Kaydın `CreatedAt` / `UpdatedAt` alanından |

- Loglanan: `Project` ve proje kayıtları (`WorkItem`, `Milestone`, görevin ilişki satırları, `Attachment`, `Risk`,
  `Requirement`, `OpenIssue`, `Meeting`, `Questionnaire`…).
- Loglanmayan: ana veri ve şirket ayarları (soru setleri, `Label`, `ProjectTemplate`, `CustomField`), `User`, `Notification`.
- Silinen satır (yalnızca görevin sorumlu, etiket ve bağlantı satırları) `Deleted` olarak, kaldıran kişiyle yazılır.
- `Changes` içinde yer almayan alanlar: `Id`, `PasswordHash`, `RowVersion` ve `AuditableEntity` alanları (bilgileri log satırında var).
- Değeri gerçekten değişmeyen alan yazılmaz; hiçbir alan değişmediyse log satırı oluşmaz.
- Alan adları C# adlarıdır (`Status`); Türkçe karşılıklarını Audit ekranı gösterir ([audit-api.md](audit-api.md)).
- Kayıt ve logu aynı transaction'da yazılır: log yazılamazsa değişiklik de geri alınır.

## Proje kayıtları (Faz 2)

Bir projeye bağlı kayıtlar (`OpenIssue`, `Meeting`, `Requirement`, `Risk`…) şu ortak kurallara uyar:

- `AuditableEntity`'den türer, `IAudited` ve `IProjectRecord` taşır: her değişiklik `AuditLogs`'a projesiyle birlikte yazılır.
- **Kod:** Kullanıcıya gösterilen `Code`, proje içinde artan 3 haneli numaradır (`AK-001`, `TT-001`).
  Yeni kayıtta projenin en büyük numarasının bir fazlası verilir. `(ProjectId, Code)` benzersizdir;
  iki kayıt aynı anda aynı numarayı alırsa ikincisi 409 ile reddedilir ve kullanıcı tekrar dener.
- **Yalnızca kayıt alan projede** eklenir ve değiştirilir: `UnderReview`, `Planned`, `Active` (Faz 8 · B8,
  `ProjectStatusRules.TakesRecords`); diğer durumlarda okunur.
- **Silinmez.** Açık konu kapatılır; yanlış girilmiş bir kayıt da gerekçesi açıklamaya yazılarak kapatılır.
- Giriş yapmış her aktif kullanıcı ekleyip düzenleyebilir (MVP kararı).

### `OpenIssue` — açık konu (Açık Konular Listesi)

Talep Sahibi ile ortak kullanılan soru, aksiyon, karar, değişiklik talebi, bağımlılık ve varsayım kayıtları.

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project) | |
| `Code` | string | `AK-001`, proje içinde artan |
| `Type` | `OpenIssueType` | |
| `Title` | string | En fazla 300 karakter |
| `Description` | string? | En fazla 2000 karakter |
| `OwnerUserId` | int? (FK → User) | Sorumlu bir ekip üyesiyse |
| `OwnerName` | string? | Sorumlu sistem dışından biriyse ("Müşteri BT", "Depo Müdürü"); en fazla 200 karakter |
| `DueDate` | DateOnly? | Termin |
| `Status` | `OpenIssueStatus` | |
| `ClosedAt` | DateTime? (UTC) | `Closed` olunca otomatik dolar, yeniden açılınca boşalır |
| `SourceMeetingId` | int? (FK → Meeting) | Kayıt bir tutanaktan aktarıldıysa |
| `SourceQuestionAnswerId` | int? (FK → QuestionAnswer), benzersiz | Faz 4 · E3. Kayıt Talep Analizi'nde bir cevaptan aktarıldıysa; bir cevap bir kez aktarılır |
| + `AuditableEntity` alanları | | |

- `OwnerUserId` ve `OwnerName`'den **tam olarak biri** doludur. `OwnerUserId` aktif bir kullanıcı olmalıdır.
- **Gecikme** saklanmaz, hesaplanır: `Status != Closed` ve `DueDate` bugünden önce.
- Kapatılan kayıt yeniden açılabilir (`Open`).

### `Meeting` — toplantı tutanağı

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project) | |
| `Code` | string | `TT-001`, proje içinde artan |
| `Type` | `MeetingType` | |
| `Date` | DateOnly | Toplantı tarihi |
| `Participants` | string | Faz 4 · E4 öncesi serbest metin (en fazla 1000 karakter). *Faz 4 · E4: `MeetingParticipant` listesi, JSON olarak (aşağıda)* |
| `Agenda` | string | En fazla 4000 karakter. Ziyarette "Ana gündem" |
| `RecordedById` | int (FK → User) | *Faz 4 · E4.* Tutanağı yazan; mevcut kayıtlarda oluşturan kişi |
| `Summary` | string? | *Faz 4 · E4.* Toplantı özeti / notlar; en fazla 4000 karakter |
| `CompletedStages` | string? | *Faz 4 · E4.* Tamamlanan aşamalar; en fazla 2000 karakter. Formda süreçten önerilir, toplantı anındaki hâliyle saklanır |
| `OngoingStages` | string? | *Faz 4 · E4.* Devam eden aşamalar; en fazla 2000 karakter |
| `NextSteps` | string? | *Faz 4 · E4.* Sonraki adımlar; en fazla 2000 karakter |
| `ReturnDate` | DateOnly? | *Faz 4 · E4.* Yalnızca `CustomerVisit`: dönüş tarihi, `Date` (gidiş) ile aynı ya da sonra; ziyarette zorunlu |
| `PlannedActivities` | string? | *Faz 4 · E4.* Yalnızca `CustomerVisit`; en fazla 4000 karakter |
| `CompletedActivities` | string? | *Faz 4 · E4.* Yalnızca `CustomerVisit`; en fazla 4000 karakter |
| + `AuditableEntity` alanları | | |

### `MeetingParticipant` — tutanağın katılımcısı (Faz 4 · E4, taslak)

Ayrı bir tablo değildir: `Meeting.Participants` kolonunda JSON listesi olarak tutulur (`[{ "name": "...", "role": "..." }]`).
Böylece tutanak güncellenirken satır silinmez ve değişiklik tutanağın denetim kaydında tek alan olarak görünür.

| Alan | Tür | Not |
| --- | --- | --- |
| `Name` | string | En fazla 100 karakter. Sistem kullanıcısına bağlanmaz (müşteri tarafı da yazılır) |
| `Role` | string? | Rol / birim / kurum ("Depo Müdürü (Demo Lojistik)"); en fazla 100 karakter |

- Tutanak başına 1–30 katılımcı; sırası korunur.
- Migration, eski `Participants` metnini virgülden bölüp sırasıyla listeye çevirir (rol boş).
- Ziyaret tutanağı ayrı bir entity değildir; `Type = CustomerVisit` olan `Meeting`'dir. Sözleşme:
  [open-issues-meetings-api.md](open-issues-meetings-api.md) → "Faz 4 · E4".

- Toplantının **kararları ve aksiyonları tutanakta ayrıca metin olarak tutulmaz**; tutanak kaydedilirken
  `OpenIssue` olarak oluşturulur ve `SourceMeetingId` ile tutanağa bağlanır:
  - her **aksiyon** → `Type = Action`, `Status = Open`, verilen sorumlu ve terminle;
  - her **karar** → `Type = Decision`, `Status = Closed`, sorumlu tutanağı kaydeden kullanıcı, termin toplantı tarihi.
- Tutanak ve aktarılan kayıtlar tek `SaveChanges` ile kaydedilir: ya hepsi ya hiçbiri.
- Tutanak detayında kararlar ve aksiyonlar `SourceMeetingId` üzerinden, güncel durumlarıyla listelenir.
  Türü `Decision` olanlar karar, diğerleri aksiyon sayılır (aksiyonun türü sonradan değiştirilse bile tutanakta kalır).
- Tutanak sonradan düzenlenebilir (tür, tarih, katılımcılar, gündem); kararlar ve aksiyonlar artık
  açık konu olduğu için Açık Konular üzerinden yönetilir.

### `Requirement` — gereksinim / User Story

API ve kararlar: [requirements-documents-api.md](requirements-documents-api.md).

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project) | |
| `Code` | string | `GR-001`, proje içinde artan |
| `Type` | `RequirementType` | |
| `Title` | string | En fazla 300 karakter |
| `Description` | string? | User Story kalıbı buraya yazılır; en fazla 4000 karakter |
| `AcceptanceCriteria` | string? | Kabul ölçütleri; en fazla 4000 karakter |
| `Priority` | `RequirementPriority` | MoSCoW |
| `Status` | `RequirementStatus` | Yeni kayıt `Draft` başlar |
| + `AuditableEntity` alanları | | |

- Silinmez; vazgeçilen gereksinim `Cancelled` yapılır ve yeniden `Draft` yapılabilir.

### `Risk` — proje riski (Risk Analiz Formu)

API sözleşmesi: [risks-api.md](risks-api.md).

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project) | |
| `Code` | string | `RSK-001`, proje içinde artan |
| `Title` | string | Risk tanımı; en fazla 300 karakter |
| `Description` | string? | En fazla 2000 karakter |
| `Category` | `RiskCategory` | |
| `Probability` | int | Olasılık, 1–5 |
| `Impact` | int | Etki, 1–5 |
| `Mitigation` | string? | Önleyici aksiyon; en fazla 2000 karakter |
| `OwnerUserId` | int (FK → User) | Sorumlu ekip üyesi; aktif bir kullanıcı olmalı |
| `IsSharedWithRequester` | bool | Talep Sahibi ile paylaşılır mı (listede "Paylaşılır / Dahili") |
| `Status` | `RiskStatus` | |
| + `AuditableEntity` alanları | | |

- **Skor** saklanmaz, hesaplanır: `Probability × Impact` (1–25).
- **Seviye** (`RiskSeverity`) skordan türetilir: 1–7 `Low`, 8–14 `Medium`, 15–25 `High`. Saklanmaz.
- Veritabanında `Probability` ve `Impact` için 1–5 kontrolü (check constraint) bulunur.
- Kapatılan risk yeniden açılabilir (`Open`).

### Seviye ve müşteri uygunluğu (kaldırıldı)

Faz 1'deki `ProjectAssessment` tablosu `RemoveProjectAssessmentsTable` ile kalktı. Yerine gelen Seviye Belirleme Şablonu (`level`)
ve Müşteri Uygunluk Anketi (`customer-fit`) Ithinka'nın kendi formlarıydı; `Assessment` modülüyle birlikte kaldırıldılar
(migration `RemoveAssessment`). `Project.Level` ve `Project.ResearchDays` kolonları düştü. Bu iki setin soruları, seçenekleri,
doldurulmuş formları ve cevapları silindi; gerçek veri yoktu, yalnızca örnek veri vardı (kayıt silmeme kuralına bilinçli
istisna). Bu cevaplardan aktarılmış açık konu varsa metni kalır, `SourceQuestionAnswerId` boşalır.
- `IAudited` ve `IProjectRecord` taşır; cevap değişiklikleri denetim kaydına projesiyle yazılır.

## Görevler (Faz 8)

Projedeki iş, Linear'daki gibi aşamalar ve görevlerle izlenir. Kurallar, uç noktalar ve hata mesajları
[work-items.md](work-items.md)'dedir; saf kurallar `WorkItemRules`, `ProjectTemplateRules`, `AttachmentRules`.

Projeye ait olanlar (`Milestone`, `WorkItem`, ilişki satırları, `Attachment`) `AuditableEntity`'den türer, `IAudited` ve
`IProjectRecord` taşır: her değişiklik projenin Kayıt Geçmişi'nde ve görevin "Değişiklik geçmişi"nde görünür.

### `Milestone` — aşama

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project) | |
| `Name` | string | En fazla 200 |
| `Description` | string? | En fazla 2000 |
| `TargetDate` | DateOnly? | Hedef tarih |
| `SortOrder` | int | Projedeki sıra |
| `IsActive` | bool | Silinmez, pasife alınır; görevleri aşamada kalır. Pasif aşamaya görev eklenmez |
| + `AuditableEntity` alanları | | |

### `WorkItem` — görev

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project) | |
| `MilestoneId` | int? (FK → Milestone) | Boşsa görev aşamasızdır |
| `Code` | string | `GRV-001`, proje içinde artan; `(ProjectId, Code)` benzersiz |
| `Title` | string | En fazla 300 |
| `Description` | string? | Düz metin, en fazla 10000 |
| `Status` | `WorkItemStatus` | Yeni görev `Backlog`. Kategorisi (`WorkItemStatusCategory`) saklanmaz |
| `Priority` | `WorkItemPriority` | |
| `DueDate` | DateOnly? | Termin |
| `RequiresApproval` | bool | "Onay gerekir": `Done`'a yalnızca Onay yetkisi olan alır; işareti de yalnızca o değiştirir (karar 21) |
| `SortOrder` | int | Grubu (aşama ya da aşamasız) içindeki sıra |
| `CompletedAt` | DateTime? (UTC) | `Done` olunca dolar |
| `CanceledAt` | DateTime? (UTC) | `Canceled` ya da `Duplicate` olunca dolar |
| + `AuditableEntity` alanları | | |

- Görev silinmez; `Canceled` ya da `Duplicate` yapılır (karar 8).
- `isBlocked` saklanmaz: beklediği görevlerden en az biri bitmemişse liste kilit gösterir.

### Görevin ilişki satırları

| Entity | Alanlar | Not |
| --- | --- | --- |
| `WorkItemAssignee` | `Id`, `ProjectId`, `WorkItemId`, `UserId` | Sorumlu; `(WorkItemId, UserId)` benzersiz. Şirketin aktif kullanıcısı |
| `WorkItemLabel` | `Id`, `ProjectId`, `WorkItemId`, `LabelId` | `(WorkItemId, LabelId)` benzersiz. Pasif etiket yeni göreve verilmez, eski görevde kalır |
| `WorkItemDependency` | `Id`, `ProjectId`, `WorkItemId`, `WaitsForId` | "`WorkItemId`, `WaitsForId`'yi bekler". `(WorkItemId, WaitsForId)` benzersiz; kendini bekleme veritabanında da engelli (check constraint). Aynı projede, döngüsüz |

- Üçü de `AuditableEntity`'dir; kaldırılınca **silinir** (kayıt silinmez kuralının istisnası). Silme, denetim kaydında
  `Deleted` olarak kaldıran kişiyle görünür.
- `ProjectId` görevinkiyle aynıdır; denetim kaydının projeye bağlanması için satırda da tutulur.

### `Label` — etiket (şirket ayarı)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `Name` | string | En fazla 50; şirket içinde benzersiz (`(TenantId, Name)`) |
| `Color` | string | `#RRGGBB`, büyük harfle saklanır |
| `IsActive` | bool | Silinmez, pasife alınır |
| + `AuditableEntity` alanları | | Denetim kaydına yazılmaz |

### `Attachment` — görev eki

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project) | |
| `WorkItemId` | int (FK → WorkItem) | |
| `FileName` | string | Kullanıcının verdiği ad; yalnızca gösterilir ve indirme adı olur, yola girmez |
| `ContentType` | string | Uzantının türü (`AttachmentRules`), tarayıcının gönderdiği değil |
| `SizeBytes` | long | En fazla 100 MB |
| `StorageKey` | string | Dosyanın `IFileStorage`'daki anahtarı (şirket ve görev klasörü, rastgele ad); tarayıcıya gönderilmez |
| `RemovedAt`, `RemovedById` | DateTime?, int? | Kaldırılınca dolar; kaldırılan ek listelenmez ve indirilemez, kaydı ve dosyası saklanır (karar 13a) |
| + `AuditableEntity` alanları | | |

Dosyanın kendisi veritabanında değil, `Storage:RootPath` klasöründedir (boşsa `App_Data/files`); yalnızca API üzerinden indirilir.

### `ProjectTemplate` — proje şablonu (şirket ayarı)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `Name` | string | En fazla 200; şirket içinde benzersiz |
| `Description` | string? | En fazla 2000 |
| `Content` | string (JSON) | Aşamalar, görevler ve bağlantılar; en fazla 200000. Biçimi [work-items.md](work-items.md) → ProjectTemplate |
| `IsActive` | bool | Silinmez, pasife alınır; pasif şablon yeni projede seçilemez |
| + `AuditableEntity` alanları | | Denetim kaydına yazılmaz |

- Hep bütün olarak okunup yazılır; bu yüzden ayrı tablolar değil tek JSON kolonudur.
- Yeni proje şablondan açılınca aşama ve görevler projeye kopyalanır; şablon sonradan değişse de proje etkilenmez.

## Bildirimler (Faz 3)

### `Notification` — uygulama içi bildirim

API sözleşmesi ve gönderim kuralları: [notifications-api.md](notifications-api.md).

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | long | |
| `UserId` | int (FK → User) | Alıcı |
| `ProjectId` | int (FK → Project) | Bildirimin ilgili olduğu proje (tıklayınca açılır) |
| `Message` | string | Gönderen modülün Türkçe metni; en fazla 500 karakter |
| `CreatedAt` | DateTime (UTC) | |
| `ReadAt` | DateTime? (UTC) | Okunduysa; ilk okunma zamanı değişmez |

- Proje verisi değildir: `AuditableEntity`'den türemez, denetim kaydına yazılmaz.
- Yetkiye gönderilen bildirim (`NotifyPermissionAsync`) gönderildiği anda o yetkisi olan her aktif kullanıcı için ayrı bir satırdır.
- Silinmez. `(UserId, ReadAt)` ve `(UserId, CreatedAt)` üzerinde indeks bulunur (okunmamış sayısı ve liste için).

## Soru bankası (Faz 4 · B1)

Üç şirket formunun (Talep Analizi, Risk Analizi, İç Onay) ortak yapısı. API sözleşmesi, formlardan çıkan yapı ve
seed biçimi: [question-bank-api.md](question-bank-api.md).

```
QuestionSet  1 ──── * Question
QuestionSet  1 ──── * QuestionOption                   (sete ait ortak seçenek)
Project      1 ──── * Questionnaire * ──── 1 QuestionSet   (projede bir set bir kez doldurulur)
Questionnaire 1 ──── * QuestionAnswer * ──── 1 Question
QuestionAnswer * ──── 0..1 QuestionOption
```

**Ana veri** (seed: `Seed/question-sets/*.json`; kullanıcı değiştirmez, denetim kaydına yazılmaz):

| Entity | Alanlar |
| --- | --- |
| `QuestionSet` | `Id`, `Code` (`request-analysis`, `risk-analysis`, `internal-approval`; benzersiz), `Name`, `SourceDocument`, `Version`, `Bands` (formlara özgü eşikler, JSON; bugün risk dereceleri) |
| `Question` | `Id`, `QuestionSetId`, `Key` (kalıcı anahtar, benzersiz), `Subcategory` (`RequestSource?`; boş = bütün alt kategoriler), `No`, `Order`, `Section?`, `Group?`, `Topic?`, `Text` (2000), `Requirement` (`QuestionRequirement?`), `ExpectedInfo?`, `RiskDescription?`, `SuggestedAction?`, `Reference?` (1000), `IsActive` |
| `QuestionOption` | `Id`, `QuestionSetId`, `Key` (kalıcı anahtar, benzersiz: `{set}/{kod}`), `Label` (500), `Meaning?` (`OptionMeaning`), `IsScored`, `RequiresNote` (form açıklama bekliyor), `Order`. Setin bütün sorularında ortaktır; soruya özgü, puanlı seçenek `RemoveAssessment` ile kalktı |

**İşlem verisi** (`AuditableEntity`, `IAudited`, `IProjectRecord`):

| Entity | Alanlar |
| --- | --- |
| `Questionnaire` | `Id`, `ProjectId`, `QuestionSetId` (`(ProjectId, QuestionSetId)` benzersiz), `Subcategory` (`RequestSource`), `Participants?` (1000), `AssessedOn?` (DateOnly), `Method?` (200; talep analizinde görüşme yöntemi, E3), `ApprovedById?` (FK → User), `ApprovedOn?` |
| `QuestionAnswer` | `Id`, `QuestionnaireId`, `ProjectId` (denetim kaydı için formunkinin aynısı), `QuestionId` (`(QuestionnaireId, QuestionId)` benzersiz), `OptionId?`, `Text?` (4000), `Note?` (2000), `Probability?` (1–3), `Severity?` (1–3) |

- Formun sonucu (uygunluk oranı, risk derecesi) ve özet **saklanmaz**, cevaplardan hesaplanır.
- Dosyadan çıkan soru silinmez, `IsActive = false` olur; cevabı korunur.
- Seed her açılışta dosyalarla eşitlenir (`QuestionSetSeeder`); dosyalar önce doğrulanır, bozuksa uygulama açılmaz.
  Dosya değişmediyse veritabanına hiçbir şey yazılmaz.
- `RequestSource`'a `Affiliated` (İlişkili şirket) eklendi; soruların üçüncü alt kategorisi. Talep formundaki karşılığı D1 ile gelir.
- Veritabanında `Probability` ve `Severity` için 1–3 kontrolü (check constraint) bulunur.

## Süreç iyileştirme (Faz 4 · E5, taslak)

Öneri, türü `Improvement` olan bir `Project` kaydıdır (Faz 8, karar 15f): kod `SI-001`, başlık `Name`, sorunun tanımı
`Description`, yürüten projenin tek atananı (`ProjectAssignee`). Öneriye özgü alanlar 1'e 1 bağlı `ProcessImprovement` tablosundadır.
Sözleşme: [process-improvement-api.md](process-improvement-api.md).

### `ProcessImprovement` — öneri bilgileri

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `ProjectId` | int (FK → Project, benzersiz) | Kaydın kendisi; türü `Improvement` olmalıdır |
| `Source` | `ImprovementSource` | Önerinin kaynağı |
| `AffectedProcess` | string | En fazla 200 |
| `ProposedSolution` | string? | Öneriyle gelen çözüm fikri; en fazla 2000 |
| `SuggestedBy` | string | Öneriyi getiren kişi (serbest metin); en fazla 200 |
| `Impact`, `Frequency`, `Ease` | int? | Önceliklendirme, 1–5; üçü birlikte dolu ya da boş. Öncelik saklanmaz, hesaplanır |
| `CurrentState`, `RootCause`, `Solution`, `PilotPlan`, `CostBenefit` | string? | Çalışma dokümanı; her biri en fazla 4000 |
| `PilotTarget`, `PilotActual` | string? | Pilotun hedefi ve gerçekleşen; en fazla 1000 |
| `PilotFeedback` | string? | En fazla 4000 |
| `PilotResult` | `PilotResult`? | Pilot değerlendirme sonucu |
| `PilotDecision` | string? | En fazla 2000 |
| + `AuditableEntity` alanları | | `IAudited` + `IProjectRecord`: değişiklikler önerinin Kayıt Geçmişi'nde görünür |

- Alanlar formlara göre dört bölümdür (öneri, önceliklendirme, çalışma, pilot). Formlar (040–042) gelince eksik alanlar
  ilgili bölüme kolon olarak eklenir.
- Veritabanında `Impact`, `Frequency`, `Ease` için 1–5 kontrolü ve "üçü birlikte" kontrolü (check constraint) bulunur.

## Şirketler (Faz 6)

Uygulama birden fazla şirketin kullanabileceği yapıdadır. Kurallar ve uç noktalar
[multi-tenancy.md](multi-tenancy.md)'de; burada yalnızca veri modeli.

### `Tenant` — uygulamayı kullanan şirket

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | Ithinka `1`'dir (Faz 6'dan önceki bütün kayıtlar ona taşındı) |
| `Code` | string | Kısa ad: küçük harf, rakam ve tire, 2–50 karakter (`ornek-lojistik`). Benzersiz; değişmez |
| `Name` | string | En fazla 200 karakter |
| `IsActive` | bool | Pasif şirketin kullanıcıları giriş yapamaz ve açık oturumları en geç bir dakika içinde kapanır. Şirket silinmez |
| `AiEnabled` | bool | Yapay zekâ yardımcıları açık mı. Yeni şirkette kapalı başlar |
| `AiDataSharingAllowed` | bool | Metinlerin dış modele gönderilmesine izin. Yeni şirkette kapalı başlar |
| `AiModel` | string? | Faz 7 · A9. Şirketin seçtiği model, en fazla 100; boşsa yapay zekâ servisinin varsayılanı |
| `AiMonthlyTokenLimit` | int? | Faz 7 · A9. Takvim ayında (UTC) girdi + çıktı token sınırı, 0'dan büyük; boşsa sınırsız |
| `CreatedAt` | DateTime (UTC) | |

`Tenant` şirkete ait bir kayıt değildir ve denetim kaydına yazılmaz.

### `KnowledgeDocument` — Bilgi Bankası belgesi

Şirketin soru sorulabilen belgesi. Şirkete aittir (`ITenantOwned`), denetim kaydına yazılmaz. Arama dizini (bölümler ve
vektörleri) veritabanında değil, yapay zekâ servisinin Qdrant'ındadır. Sözleşme: [knowledge-base.md](knowledge-base.md).

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `TenantId` | int | |
| `Title` | string | En fazla 200; verilmezse dosya adının uzantısız hali |
| `FileName` | string | Kullanıcının verdiği ad; yalnızca gösterilir ve indirme adı olur, yola girmez |
| `ContentType` | string | Uzantının türü (`KnowledgeDocumentRules`) |
| `SizeBytes` | long | En fazla 10 MB |
| `StorageKey` | string | `IFileStorage` anahtarı (`{şirket}/knowledge/{rastgele}.uzantı`); tarayıcıya gönderilmez |
| `Status` | `KnowledgeDocumentStatus` | `Indexed` (aramada), `Failed` (kaydedildi, dizine eklenemedi) |
| `ChunkCount` | int | Dizindeki bölüm sayısı |
| `CharacterCount` | int | İşlenen metnin uzunluğu |
| `Truncated` | bool | Metin 300.000 karakteri geçtiği için yalnızca başı işlendi |
| `EmbeddingModel` | string? | Bölümlerin işlendiği model; model değişince belge yeniden işlenir |
| `IndexedAt` | DateTime? | Son başarılı işleme (UTC) |
| `RemovedAt`, `RemovedById` | DateTime?, int? | Kaldırılınca dolar; listelenmez, indirilemez, cevapta gösterilmez; kaydı ve dosyası saklanır |
| + `AuditableEntity` alanları | | |

### Mesajlar (`Chat`)

Özel konuşma, proje grubu ve asistan konuşması; kurallar ve API: [chat.md](chat.md). Üç tablo da `ITenantOwned`'dır, silinmez
ve denetim kaydına yazılmaz.

| Tablo | Alanlar |
| --- | --- |
| `Conversations` | `Kind` (`ConversationKind`: `Direct`, `Project`, `Assistant`), `ProjectId` (grup ve projeli asistan konuşması), `DirectKey` (`"küçükId:büyükId"`; `(TenantId, DirectKey)` benzersiz), `Title` (asistan konuşması), `CreatedById`, `CreatedAt`, `LastMessageAt`. Proje başına tek grup: `Kind = 'Project'` için `(TenantId, ProjectId)` benzersiz |
| `ConversationMembers` | `ConversationId`, `UserId` (birlikte benzersiz), `LastReadMessageId`. Proje grubunda yalnızca okunma yerini tutar; üyelik `ProjectPeople.WorksOn` ile hesaplanır |
| `ChatMessages` | `ConversationId`, `AuthorKind` (`User`, `Assistant`), `SenderId` (asistanda boş), `Text` (kişi en fazla 4000, kolon 8000), `CreatedAt` |

### `AiUsage` — yapay zekâ çağrısı (Faz 7 · A9)

Her yardımcı çağrısı, başarısız olanlar da. Şirkete aittir (`ITenantOwned`), denetim kaydına yazılmaz, sonradan değişmez.
Kurallar: [configurability.md](configurability.md) → Yapay zekâ modeli ve kullanımı.

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | long | |
| `TenantId` | int | |
| `UserId` | int (FK → User) | Yardımcıyı kullanan kişi |
| `ProjectId` | int? (FK → Project) | E-postadan talep taslağında boş |
| `Assistant` | `AiAssistant` | |
| `Model` | string | Cevap veren model (yedek model devreye girdiyse o); başarısız çağrıda istenen model |
| `InputTokens`, `OutputTokens` | int? | Ses kaydında ve sağlayıcı bildirmediğinde boş |
| `AudioSeconds` | int? | Yalnızca ses kaydında |
| `DurationMs` | int | |
| `Succeeded` | bool | |
| `CreatedAt` | DateTime (UTC) | İndeks: `(TenantId, CreatedAt)` |

### Her tablodaki `TenantId`

- `Tenants` dışındaki her entity `ITenantOwned` uygular (`int TenantId`, FK → Tenant). `User` istisnadır (yukarıda).
- `TenantId`'yi kaydederken `TenantInterceptor` doldurur; kodda elle atanmaz. Kayıt başka şirkete taşınamaz.
- Okurken global sorgu filtresi yalnızca isteğin şirketini gösterir. Sayaçlar (Proje No, `SI-` …) şirket içinde
  sayar: iki şirketin de 1 numaralı projesi olabilir.
- Kodla aranan benzersizlikler şirkete göredir: `(TenantId, Code)`.

### Şablondan gelen kayıtlar

Faz 8 · B8'den beri şirketlere şablon kopyalanmaz; yeni şirket boş başlar. Yalnızca Ithinka'nın soru setleri
`Seed/question-sets` dosyalarından gelir:

| Alan | Tür | Not |
| --- | --- | --- |
| `QuestionSet.TemplateCode` | string? | Geldiği dosyanın kodu (ör. `risk-analysis`). Şirketin kendi eklediği sette boş |
| `QuestionSet.IsCustomized` | bool | Şirket seti değiştirdi mi. `true` ise açılıştaki eşitleme bu sete dokunmaz |

### `CustomField` — şirketin talep formuna eklediği alan (Faz 7 · A6)

Tanım şirket verisidir; değer projede (`Project.CustomValues`) anahtarla tutulur. Kurallar ve uç noktalar:
[configurability.md](configurability.md) → Şirkete özel alanlar.

| Alan | Tür | Not |
| --- | --- | --- |
| `Id` | int | |
| `TenantId` | int | `ITenantOwned` |
| `Key` | string | Küçük harf, rakam, tire; 2–50. Şirket içinde benzersiz (`(TenantId, Key)`); değişmez |
| `Label` | string | 1–100 |
| `Type` | `CustomFieldType` | Değişmez |
| `Options` | string[] (JSON) | Yalnızca `Select`; 1–50 seçenek, her biri 1–100 |
| `IsRequired` | bool | Talep kaydedilirken aranır |
| `HelpText` | string? | En fazla 300 |
| `Order` | int | Formdaki sıra |
| `IsActive` | bool | Alan silinmez, pasife alınır |
| + `AuditableEntity` alanları | | |

## Enum'lar

| Enum | Değerler |
| --- | --- |
| `Permission` | *(Faz 7 · A2; `UserRole`'ün yerini aldı)* *(Faz 8 · B9)* `Analysis` (Analiz), `ProjectManagement` (Proje Yönetimi), `Approval` (Onay). Faz 7'deki `Sales`, `Development`, `Testing` kalktı; satırları migration `RemoveSalesDevelopmentTestingPermissions` sildi, bu işler artık etiket. Türkçe adları yalnızca `PermissionNames`'te yazılır |
| `RequestSource` | `Internal` (Kurum içi), `External` (Dış, müşteri), `Affiliated` (İlişkili şirket; soru bankası için, talep formunda yok) |
| `RequestChannel` | `Email` (E-posta), `Phone` (Telefon), `Meeting` (Toplantı), `Other` (Diğer). Faz 4 öncesindeki `Written` / `Verbal` migration ile çevrildi |
| `ProjectPriority` | `Low`, `Medium`, `High` |
| `ProjectStatus` | *(Faz 8)* `UnderReview` (Değerlendirmede), `Planned` (Planlandı), `Postponed` (Ertelendi), `Active` (Devam Ediyor), `Closed` (Tamamlandı), `Rejected` (Reddedildi), `Lost` (Kaybedildi), `Redirected` (Yönlendirildi) |
| `ProjectStatusCategory` | *(Faz 8, saklanmaz)* `Waiting`, `Planned`, `Started`, `Completed`, `Canceled`; eşleşme [work-items.md](work-items.md) → 3.4 |
| `ProjectKind` | *(Faz 8)* `Request` (Talep / proje), `Improvement` (Süreç iyileştirme) |
| `WorkItemStatus` | *(Faz 8, sabit)* `Backlog` (Bekleyen), `Todo` (Yapılacak), `InProgress` (Devam Ediyor), `InReview` (İncelemede), `Done` (Tamamlandı), `Canceled` (İptal Edildi), `Duplicate` (Mükerrer) |
| `WorkItemStatusCategory` | *(Faz 8, saklanmaz)* `Waiting` (Backlog), `NotStarted` (Todo), `Started` (InProgress, InReview), `Completed` (Done), `Canceled` (Canceled, Duplicate) |
| `WorkItemPriority` | *(Faz 8)* `None` (Öncelik yok), `Urgent` (Acil), `High` (Yüksek), `Medium` (Orta), `Low` (Düşük) |
| `RequestDecisionKind` | `Reject` (Ret), `Postpone` (Erteleme) |
| `DecisionReason` | `StrategicMisfit` (Stratejik uyumsuzluk), `InsufficientValue` (Yetersiz iş değeri / fayda), `BudgetConstraint` (Bütçe kısıtı), `CapacityShortage` (Kaynak / kapasite yetersizliği), `TechnicalInfeasibility` (Teknik uygulanabilirlik), `LegalNonCompliance` (Yasal / mevzuat uyumu), `UnacceptableRisk` (Kabul edilemez risk), `Prioritization` (Önceliklendirme), `InsufficientInformation` (Yetersiz / belirsiz talep bilgisi), `Other` (Diğer) |
| `AuditAction` | `Created` (Oluşturuldu), `Updated` (Güncellendi), `Deleted` (Silindi) |
| `OpenIssueType` | `Question` (Soru), `Action` (Aksiyon), `Decision` (Karar), `ChangeRequest` (Değişiklik Talebi), `Dependency` (Bağımlılık), `Assumption` (Varsayım) |
| `OpenIssueStatus` | `Open` (Açık), `InProgress` (Devam ediyor), `Closed` (Kapandı) |
| `RiskCategory` | `Technical` (Teknik), `Scope` (Kapsam), `Stakeholder` (Paydaş), `Schedule` (Takvim), `Cost` (Maliyet), `Data` (Veri), `SecurityPrivacy` (Güvenlik / KVKK), `Supplier` (Tedarikçi) |
| `RiskStatus` | `Open` (Açık), `Monitoring` (İzleniyor), `Closed` (Kapandı) |
| `RiskSeverity` | `Low` (Düşük, skor 1–7), `Medium` (Orta, 8–14), `High` (Yüksek, 15–25). Saklanmaz, yalnızca DTO'da ve filtrede |
| `QuestionRequirement` | `Required` (Zorunlu), `Conditional` (Duruma bağlı) |
| `OptionMeaning` | `Complete`, `Partial`, `Open`, `Negative`, `NotApplicable`; formlardaki karşılıkları: [question-bank-api.md](question-bank-api.md) → Kavramlar |
| `ImprovementSource` | *(Faz 4 · E5)* `Retrospective` (Proje kapanışı / retrospektif), `DefectOrComplaint` (Hata, sapma, müşteri şikâyeti), `EmployeeSuggestion` (Çalışan önerisi), `ManagementGoal` (Yönetim hedefi) |
| `ImprovementPriority` | *(Faz 4 · E5, saklanmaz)* `High` (Yüksek), `Medium` (Orta), `Low` (Düşük) |
| `PilotResult` | *(Faz 4 · E5)* `Met` (Karşılandı), `PartiallyMet` (Kısmen karşılandı), `NotMet` (Karşılanmadı) |
| `MeetingType` | `RequestInterview` (Talep Görüşmesi), `AnalysisSession` (Analiz Oturumu), `KickOff` (Proje Başlangıç / Kick-off), `Review` (Gözden Geçirme), `Internal` (Departman İçi), `CustomerVisit` (Müşteri Ziyareti), `Handover` (Devir Görüşmesi), `ProjectEvaluation` (Proje Değerlendirme) |
| `RequirementType` | `Business` (İş gereksinimi), `Functional` (Fonksiyonel), `NonFunctional` (Fonksiyonel olmayan) |
| `RequirementPriority` | `MustHave` (Olmazsa olmaz), `ShouldHave` (Olmalı), `CouldHave` (Olabilir), `WontHave` (Bu sürümde yok) |
| `RequirementStatus` | `Draft` (Taslak), `InReview` (İncelemede), `Approved` (Onaylandı), `Cancelled` (İptal edildi) |
| `CustomFieldType` | *(Faz 7 · A6)* `Text` (Metin), `Number` (Sayı), `Date` (Tarih), `Select` (Seçim), `Boolean` (Evet / Hayır) |
| `AiAssistant` | *(Faz 7 · A9)* `MeetingSuggestions` (Tutanak önerileri), `RiskSuggestions` (Metinden risk önerisi), `RiskAssessment` (Risk puanı önerisi), `RequestDraft` (E-postadan talep taslağı), `Transcription` (Ses kaydından metin) |

## Görev ve proje durumu kuralları

Akışın ilerleme kuralları Faz 8 ile kalktı. Görevin durum, bekleme ve onay kuralları ile projenin durum geçişleri
[work-items.md](work-items.md) → 3'tedir (`WorkItemRules`, `ProjectStatusRules`; ikisi de veritabanısız test edilir).

## Alınan kararlar

1. ~~Kullanıcı başına tek rol (enum).~~ Faz 7 · A2: rol yerine yetkiler; kullanıcı başına sıfır ya da daha fazla (`UserPermission`).
2. ~~Talebi ileten kişi bir `User` değildir; `Project.RequesterName` metin alanında tutulur.~~ Alan kalktı (`SimplifyRequestForm`).
3. ~~Mevcut adım `Project.CurrentStepId` alanında tutulur; sorgular kolaylaşır.~~ Faz 8: akış kalktı, mevcut adım yok.
4. ~~Talep sahibi (müşteri firma / birim) ayrı bir tablo değildir; `Project.CustomerName` metin alanında tutulur.~~ Alan kalktı (`SimplifyRequestForm`).
5. ~~Bir karar adımının birden fazla dönüş seçeneği olabilir; seçenekler `ProcessStepJump` tablosunda tutulur.~~ Faz 8: akış kalktı.
6. ~~2.3 bir adım değildir; yöneticinin her adımda kullanabileceği "Talebi reddet" işlemiyle karşılanır.~~ Faz 8: talebi reddetmek Talep Ret / Erteleme Formu ile, Onay yetkisiyle yapılır.
7. ~~`ApproverPermission` dolu olan adımı yalnızca o yetkisi olan kapatabilir (5.1: Teklif ve anlaşma hazırlar, Onay ve karar onaylar).~~ Faz 8: onay adımı yerine görevde "Onay gerekir" işareti (karar 21).
8. Denetim kaydı alan bazında eski/yeni değer tutar ve proje bazında listelenebilir (`AuditLog.ProjectId`); şirket ayarları loglanmaz.
9. Açık konunun sorumlusu bir kullanıcı (`OwnerUserId`) **ya da** sistem dışından biri (`OwnerName`) olabilir.
10. Proje kayıtlarının kodu proje içinde artar (`AK-001`, `TT-001`).
11. Proje kayıtları yalnızca kayıt alan projede (Faz 8: Değerlendirmede, Planlandı, Devam Ediyor) eklenir ve değiştirilir; silinmez.
12. Tutanaktaki kararlar ve aksiyonlar ayrı metin olarak değil, tutanağa bağlı açık konu olarak tutulur.
13. Gereksinim ve User Story tek kayıttır (`Requirement`); User Story açıklamaya yazılır.
14. ~~Takip edilen dokümanlar seviyeye bağlı değildir; projede gerekmeyen doküman `NotRequired` işaretlenir.~~ Faz 8: doküman takibi kalktı; doküman bir görevdir, dosyası göreve eklenir.
15. *(Taslak)* Risk skoru ve seviyesi saklanmaz, olasılık ve etkiden hesaplanır; riskin sorumlusu yalnızca ekip üyesidir.
    Ayrıntılar ve onay bekleyen diğer kararlar: [risks-api.md](risks-api.md) → "Ekip onayı bekleyen kararlar".
16. ~~*(Faz 4 · B2 ile değişti)* Seviye ve uygunluk formları soru bankasında tutulur (`ProjectAssessment` kaldırıldı);
    seviye yalnızca "Seviyeyi uygula" ile `Project.Level`'e yazılır.~~ Seviye ve uygunluk `Assessment` modülüyle kalktı
    (`RemoveAssessment`; yukarıda "Seviye ve müşteri uygunluğu").
17. *(Taslak)* Bildirimler kişi başına satırdır; gönderen modüller `INotificationService`'i değiştirmeden kullanır.
    Ayrıntılar: [notifications-api.md](notifications-api.md) → "Ekip onayı bekleyen kararlar".
18. ~~*(Faz 4)* Akışlar veri olarak tutulur (`ProcessFlow`); her kayıt tek bir akışı izler. Akışlar şirketin beş akışıdır; eski 13 aşamalı akış geçersizdir ve kaldırılır (uygulama canlıda olmadığı için veritabanı yeni akışlarla baştan kurulur).~~ Faz 8: akışlar kalktı (karar 14).
19. ~~*(Faz 4)* Adımın yapılıp yapılmayacağı üç koşulla belirlenir (dış talep, teklif, en düşük seviye); koşulu sağlanmayan adım atlanır ve kaydı tutulmaz.~~ Faz 8: atlama kuralları akışla birlikte kalktı.
20. ~~*(Faz 4)* Süreç iyileştirme önerisi, kaynak planlama haftası ve faturalama ayı ayrı tablo değil, kendi akışını izleyen birer `Project` kaydıdır; akışın türü (`ProcessFlowKind`) kaydın hangi menüde listeleneceğini belirler.~~ Faz 8: süreç iyileştirme `Kind = Improvement` olan projedir; kaynak planlama ve faturalama kaydı yok.
21. *(Faz 4, taslak)* Şirket formları tek bir soru bankası yapısında tutulur; alt kategori talep kaynağıdır, iş tipi akışın
    anahtarıdır (`ProcessFlow.Code`). Ayrıntılar: [question-bank-api.md](question-bank-api.md) → "Ekip onayı bekleyen kararlar".
    *(Faz 8 · B6'da setin iş tipine göre seçilmesi kalkar.)*
22. *(Faz 8)* Projedeki iş aşama ve görevlerle izlenir; görev durumları sabittir (karar 3), bekleme bağlantıları döngüsüzdür (7a, 7b).
23. *(Faz 8)* Görevin sorumlu, etiket ve bağlantı satırları kaldırılınca silinir; silme denetim kaydında görünür.
24. *(Faz 8)* Görev ekinin dosyası veritabanında değil `IFileStorage`'dadır; kaldırılan ekin kaydı ve dosyası saklanır.
25. *(Faz 8)* Proje şablonu tek JSON kolonudur; şablondan açılan proje şablonun sonraki değişikliklerinden etkilenmez.

## Seed verisi

Seed, EF Core'un `HasData` yöntemiyle değil JSON dosyalarıyla yapılır (`Isdlc.Infrastructure/Seed/`, derlemeye gömülü).
Faz 8 · B8'den beri dosyalar yalnızca **Ithinka**'ya uygulanır; yeni şirket boş başlar (soru setlerini, etiketlerini ve proje
şablonlarını kendisi girer).

**`Seed/question-sets/*.json`:** Ithinka'nın beş soru seti. Her açılışta Ithinka'nın değiştirmediği setler
(`IsCustomized = false`) dosyayla eşitlenir; set dosyaya `TemplateCode` ile bağlanır. Biçim:
[question-bank-api.md](question-bank-api.md).

**`Seed/users.json`:** Prototipteki 7 kişi (`fullName`, `email`, `permissions`, isteğe bağlı `isTenantAdmin`). Kullanıcılar
tablosu boşsa yüklenir. Dosyada parola yoktur; geliştirme ortamında test parolası yapılandırmadan (`dotnet user-secrets`,
`Identity:TestPassword`) okunur, depoya gerçek parola yazılmaz.

**`Seed/sample-projects.json`** (yalnızca geliştirme ortamı; veritabanında hiç proje yokken yüklenir):
- `labels`: örnek görevlerin kullandığı etiketler (ad, renk); şirkette aynı adla etiket varsa olduğu gibi kalır.
- `projects`: her durumdan örnek talep ve projeler. Kullanıcılara `Id` ile değil e-posta ile bağlanır
  (`ownerEmail`). Reddedilen, kaybedilen ve ertelenen projenin `decision`'ı (Talep Ret /
  Erteleme Formu) vardır; ek geliştirme `parentCode` ile bağlanır ve ana projesinden sonra yazılır.
- Projenin isteğe bağlı `milestones`, `workItems` ve `links` listeleri proje şablonu biçimindedir (anahtarlar yalnızca o
  projede geçerlidir); görevde ayrıca `status`, `assignees` (e-posta), `dueDate` ve etiket adları (`labels`) bulunur.
  Görevler dosyadaki sırayla `GRV-001`'den numaralanır.
- Yükleyici görevleri şablon kurallarıyla (`ProjectTemplateRules`) doğrular; ayrıca başlamış bir görevin bitmemiş bir görevi
  beklemesine izin vermez. Dosyada hata varsa uygulama açılırken hangi projede olduğunu söyleyerek durur.
- Tamamlanma ve iptal zamanları projenin başlangıcından itibaren görev başına bir gün artar, bugünü geçmez.
