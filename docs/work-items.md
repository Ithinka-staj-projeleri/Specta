# Görevler — Sözleşme

Faz 8'in uygulama ayrıntıları: veri modeli, kurallar, uç noktalar, dosya ekleri, proje durumları, kaldırılanlar, hata
mesajları ve testler. Plan, kararlar ve iş dağılımı: [phase-8-plan.md](phase-8-plan.md).
Durum: **onaylandı** (2 Aralık 2026, #203). Sorumlu: Dide (B1). Uygulama: B2–B11.
Saf kurallar uygulandı: `WorkItems/WorkItemRules.cs` (#202, Erva); bu belge onlarla aynı kuralları anlatır.
Görev ekleri ve dosya depolama (B3, Bölüm 4.4 ve 6) uygulandı: `AttachmentService`, `LocalFileStorage` (#205, Dide).

"Karar 7a" plan Bölüm 3'teki 7a numaralı karardır. Kurallar uygulandıkça AGENTS.md'ye taşınır (Bölüm 13).

Bütün uç noktalar AGENTS.md Bölüm 7'deki ortak kurallara uyar: `/api/v1/` öneki, enum'lar metin, tarihler UTC / ISO 8601,
hatalar `ProblemDetails`, listeler `items` + `totalCount`, JSON alanları camelCase. Aşağıdaki yollar `/api/v1/` olmadan yazıldı.

## 1. Kavramlar

| Ekranda | Kodda | Ne |
| --- | --- | --- |
| Görev | `WorkItem` | Projede yapılacak bir iş. Kodu `GRV-001` |
| Aşama | `Milestone` | Projede görevleri gruplayan kilometre taşı. Görev aşamasız da durabilir |
| Durum | `WorkItemStatus` | Görevin sabit 7 durumu; kategorisi `WorkItemStatusCategory` (saklanmaz) |
| Öncelik | `WorkItemPriority` | Yok, Acil, Yüksek, Orta, Düşük |
| Sorumlu | `WorkItemAssignee` | Görevin sorumlularından biri (görev başına sıfır ya da daha fazla) |
| Etiket | `Label` / `WorkItemLabel` | Şirketin tanımladığı etiket / göreve verilmesi |
| Bekleme bağlantısı | `WorkItemDependency` | "Bu görev, şu görevi bekler" |
| Onay gerekir | `WorkItem.RequiresApproval` | İşaretli görevi "Tamamlandı"ya yalnızca Onay yetkisi olan alır |
| Belge (görev eki) | `Attachment` | Göreve eklenen PDF, Excel ya da Word dosyası |
| Proje şablonu | `ProjectTemplate` | Şirketin kurduğu aşama ve görev listesi; yeni proje bundan açılabilir |
| Projenin durumu | `ProjectStatus` | Sabit 8 durum; kategorisi `ProjectStatusCategory` (saklanmaz) |

Modülün kod adı `WorkItems` (backend `Isdlc.*/WorkItems/`, frontend `features/work-items/`). Etiket ve proje şablonu da bu
modüldedir. Dosya depolama `Common` altındadır, çünkü ileride başka kayıtlar da dosya alabilir.

## 2. Veri modeli

Bütün yeni entity'ler `ITenantOwned` uygular (`TenantId`'yi `TenantInterceptor` doldurur). Projeye ait olanlar
`AuditableEntity`'den türer, `IAudited` ve `IProjectRecord` taşır: her değişiklik `AuditLogs`'a projesiyle birlikte yazılır
ve görevin değişiklik geçmişinde görünür. Bütün ilişkiler `Restrict`.

### `Milestone` — aşama (tablo `Milestones`)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id`, `TenantId`, `ProjectId` | int | |
| `Name` | string | En fazla 200 karakter, zorunlu |
| `Description` | string? | En fazla 2000 karakter |
| `TargetDate` | `DateOnly?` | Hedef tarih |
| `SortOrder` | int | Proje içinde sıra (1'den başlar) |
| `IsActive` | bool | Aşama silinmez, pasife alınır (karar 8). Pasif aşama listede en altta, soluk görünür; ona yeni görev bağlanamaz |
| + `AuditableEntity` | | |

Aşamanın kodu yoktur. İlerlemesi saklanmaz, hesaplanır: aşamadaki görevlerin kategorilere göre sayısı.

### `WorkItem` — görev (tablo `WorkItems`)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id`, `TenantId`, `ProjectId` | int | |
| `MilestoneId` | int? (FK → Milestone) | Aynı projenin aktif aşaması ya da boş |
| `RequirementId` | int? (FK → Requirement) | Görevin yapıldığı gereksinim ya da boş (3.6a) |
| `Code` | string | `GRV-001`, proje içinde artan (`RecordCodes.NextNumberAsync`); `(ProjectId, Code)` benzersiz |
| `Title` | string | En fazla 300 karakter, zorunlu |
| `Description` | string? | En fazla 10000 karakter; düz metin, satır sonları korunur |
| `Status` | `WorkItemStatus` | Yeni görev `Backlog` |
| `Priority` | `WorkItemPriority` | Varsayılan `None` |
| `DueDate` | `DateOnly?` | Termin |
| `RequiresApproval` | bool | "Onay gerekir" (karar 21) |
| `SortOrder` | int | Aynı gruptaki (aşama ya da aşamasız) sıra |
| `CompletedAt`, `CanceledAt` | `DateTime?` | `WorkItemRules.TimestampsAfter` doldurur; elle yazılmaz |
| + `AuditableEntity` | | |

### İlişki tabloları

| Tablo | Alanlar | Not |
| --- | --- | --- |
| `WorkItemAssignees` | `Id`, `TenantId`, `WorkItemId`, `UserId` | `(WorkItemId, UserId)` benzersiz. Kullanıcı aynı şirketin aktif kullanıcısı olmalı |
| `WorkItemLabels` | `Id`, `TenantId`, `WorkItemId`, `LabelId` | `(WorkItemId, LabelId)` benzersiz. Yeni bağlanan etiket aktif olmalı |
| `WorkItemDependencies` | `Id`, `TenantId`, `WorkItemId`, `WaitsForId` | `WorkItemId`, `WaitsForId`'yi bekler. `(WorkItemId, WaitsForId)` benzersiz; ikisi aynı projede |

Üçü de `IAudited` ve `IProjectRecord` taşır (`ProjectId` görevden okunur, kolon olarak da tutulur). **İlişki satırı silinir**:
sorumlu, etiket ya da bağlantı kaldırılınca satır gider, ekleme ve kaldırma denetim kaydında kalır. "Kayıt silinmez" kuralı
görev, aşama, etiket ve ekler içindir; ilişki satırları bu kuralın istisnasıdır.

### `Label` — etiket (tablo `Labels`)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id`, `TenantId` | int | |
| `Name` | string | En fazla 50 karakter; şirket içinde benzersiz `(TenantId, Name)` |
| `Color` | string | `#RRGGBB`, 7 karakter. Ekran 12 renklik bir paletten seçtirir |
| `IsActive` | bool | Silinmez, pasife alınır (karar 5) |
| + `AuditableEntity` | | Proje kaydı değil; `IAudited` taşımaz |

### `Attachment` — görev eki (tablo `Attachments`)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id`, `TenantId`, `ProjectId`, `WorkItemId` | int | |
| `FileName` | string | Kullanıcının verdiği ad, en fazla 255 karakter. Yalnızca gösterim ve indirme adı |
| `ContentType` | string | En fazla 100 karakter |
| `SizeBytes` | long | |
| `StorageKey` | string | En fazla 300 karakter; diskteki göreli yol (Bölüm 6). API cevabında yer almaz |
| `RemovedAt`, `RemovedById` | `DateTime?`, `int?` | Kaldırılmışsa dolu (karar 13a); kaldırılan ek listede görünmez |
| + `AuditableEntity` | | `IAudited`, `IProjectRecord` |

### `ProjectTemplate` — proje şablonu (tablo `ProjectTemplates`)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id`, `TenantId` | int | |
| `Name` | string | En fazla 200 karakter; şirket içinde benzersiz |
| `Description` | string? | En fazla 2000 karakter |
| `Content` | string (JSON) | Aşamalar, görevler ve bağlantılar; biçimi aşağıda. En fazla 200000 karakter |
| `IsActive` | bool | Silinmez, pasife alınır; pasif şablon yeni projede seçilemez |
| + `AuditableEntity` | | Proje kaydı değil |

Şablon hep bütün olarak okunup yazılır ve parçalarına göre sorgulanmaz; bu yüzden ayrı tablolar yerine tek JSON kolonudur
(`Project.CustomValues` gibi). Biçim:

```json
{
  "milestones": [ { "key": "m1", "name": "Talep ve Ön Analiz", "description": null } ],
  "workItems": [
    { "key": "w1", "milestoneKey": "m1", "title": "Talep alınır", "description": null,
      "priority": "None", "requiresApproval": false, "labelIds": [3] },
    { "key": "w2", "milestoneKey": "m1", "title": "Kapsam onaylanır", "description": null,
      "priority": "High", "requiresApproval": true, "labelIds": [] }
  ],
  "links": [ { "workItemKey": "w2", "waitsForKey": "w1" } ]
}
```

- `key`'ler yalnızca şablon içinde geçerlidir (en fazla 20 karakter). Sıra, dizideki sıradır.
- Kaydederken doğrulanır: anahtarlar benzersiz, `milestoneKey` ve bağlantı anahtarları var olan kayda bakar, bağlantılarda
  döngü yok (`WorkItemRules.Waits` ile), etiketler şirketin etiketi. Hata `FieldValidationException` ile ilgili alanda döner
  (`errors: { "content.workItems[1].milestoneKey": [...] }`; yol, istekteki JSON alanıdır).
- Pasife alınmış etiket şablonda kalabilir; şablon uygulanırken pasif etiket atlanır.
- Şablonda sorumlu, termin ve durum yoktur: bunlar projeye özeldir.

### `Project` (değişenler)

| Alan | Değişiklik |
| --- | --- |
| `Status` | `ProjectStatus`'a `UnderReview` ve `Planned` eklenir (Bölüm 3.4). Yeni kayıt `UnderReview` |
| `Kind` | **Yeni** `ProjectKind`: `Request`, `Improvement` (karar 16). Süreç İyileştirme kaldırılınca kolon da kalktı (`RemoveProcessImprovements`) |
| `ProcessFlowId`, `CurrentStepId`, `StepRecords` | Kalkar (karar 14) |
| `RequiresOffer`, `RequiresNda` | Kalkar (karar 15d, 15e) |

## 3. Kurallar

### 3.1 Görevin durumu (karar 3, 7a, 21)

Saf kurallar `WorkItemRules`'tadır ve veritabanısız test edilir. Bir durum değişikliği şu sırayla kontrol edilir:

1. **Yetki (403):** görev "Onay gerekir" işaretliyse ve yeni durum `Done` ise kullanıcının **Onay** yetkisi olmalı
   (`WhyCannotChangeStatus`). Görev hangi durumdan gelirse gelsin aynıdır.
2. **Bekleme (400):** yeni durum `InProgress`, `InReview` ya da `Done` ise beklediği görevlerin hepsi bitmiş olmalı:
   `Done`, `Canceled` ya da `Duplicate` (`WhyWaiting`). `Backlog` ve `Todo` arasında serbestçe gezilir.
3. **Zaman damgaları:** `CompletedAt` ve `CanceledAt` `TimestampsAfter` ile güncellenir.

| Durum | Kodda | Kategori (`WorkItemStatusCategory`) |
| --- | --- | --- |
| Bekleyen | `Backlog` | `Waiting` (Bekliyor) |
| Yapılacak | `Todo` | `NotStarted` (Başlanmadı) |
| Devam Ediyor | `InProgress` | `Started` (Başladı) |
| İncelemede | `InReview` | `Started` (Başladı) |
| Tamamlandı | `Done` | `Completed` (Tamamlandı) |
| İptal Edildi | `Canceled` | `Canceled` (İptal) |
| Mükerrer | `Duplicate` | `Canceled` (İptal) |

- Kural yalnızca **değişiklik** anında bakar. Beklenen görev sonradan yeniden açılırsa, başlamış görevler geri alınmaz.
- Durumu değiştirmek, kural 1 dışında herkese açıktır (karar 22).

### 3.2 Onay işareti (karar 21)

- "Onay gerekir" işaretini koymak ve kaldırmak **Onay** yetkisi ister (`WhyCannotChangeApprovalFlag`).
- Yeni görevde işaret varsayılan olarak kapalıdır. Onay yetkisi olmayan kişi işaretli görev açamaz (403); şablondan gelen
  işaret ise şablonu uygulayan kişinin yetkisine bakmaz, şablonun kendisi yöneticinin kontrolündedir.

### 3.3 Bekleme bağlantısı (karar 7a–7c)

- Eklemek ve kaldırmak **Proje Yönetimi** yetkisi ister (`WhyCannotEditLinks`, 403).
- Reddedilen bağlantılar (`WhyCannotLink`, 400): görev kendini bekleyemez; başka projenin görevini bekleyemez; aynı bağlantı
  ikinci kez eklenemez; döngü kuramaz (A, B'yi bekliyorsa B, A'yı doğrudan ya da dolaylı bekleyemez).
- **"Önceki göreve bağla":** ayrı bir uç nokta değildir. Ekran, aynı gruptaki bir önceki görevi bulup bağlantı ekleme
  ucunu çağırır. Yetkisi olmayan kişiye düğme kapalı görünür.
- Görevin cevabında iki liste döner: `waitsFor` (beklediği görevler) ve `waitedBy` (bu görevi bekleyenler); her biri
  `{ id, code, title, status }`. `isBlocked` alanı, beklediği görevlerden en az biri bitmemişse `true` (listede kilit işareti).

### 3.4 Projenin durumu (karar 17, 17a, 17b)

| Durum (ekranda) | Kodda | Kategori (`ProjectStatusCategory`) | Kim alır | Kim geri alır |
| --- | --- | --- | --- | --- |
| Değerlendirmede | `UnderReview` | `Waiting` | Herkes | — |
| Planlandı | `Planned` | `Planned` | Herkes | — |
| Ertelendi | `Postponed` | `Planned` | Onay, yalnızca erteleme kararıyla | Onay |
| Devam Ediyor | `Active` | `Started` | Herkes | — |
| Tamamlandı | `Closed` | `Completed` | Proje Yönetimi | Proje Yönetimi |
| Reddedildi | `Rejected` | `Canceled` | Onay, yalnızca ret kararıyla | Onay |

- "Kim geri alır": o durumdan başka bir duruma geçirmek. "—" olanlarda geçiş herkese açıktır.
- Kaybedildi (`Lost`) ve Yönlendirildi (`Redirected`) bir şirketin satış akışından geliyordu; 9 Aralık 2026'da kalktı ve bu
  projeler Reddedildi oldu (`RemoveLostAndRedirectedStatuses`). Nedeni ret kararında, eski durumu kayıt geçmişinde kalır.
- Kurallar saf bir sınıfta yazılır (`Projects/ProjectStatusRules.cs`, B8) ve bütün geçişler veritabanısız test edilir.
- `UnderReview → Active` için ayrı bir kural yoktur; ekran, projede ilk görev başlayınca projeyi "Devam Ediyor"a almayı önerir.
- Bugünkü "Ret / Erteleme / Geri al" uç noktaları akıştan çıkar ve proje altına taşınır (Bölüm 4.7).

### 3.5 Kayıt yazılabilen proje

Bugün proje kayıtları (risk, açık konu, tutanak, gereksinim…) yalnızca `Active` projede yazılabiliyor
(`ProjectAccess.GetWritableProjectAsync`). Talep artık `UnderReview` olarak açıldığı için kural değişir:

- **Yazılabilir:** `UnderReview`, `Planned`, `Active`.
- **Yalnızca okunur:** `Postponed`, `Closed`, `Rejected` (409, bugünkü mesaj).

Görevler, aşamalar ve ekler de bu kurala uyar. Kural bütün proje kayıtlarını etkilediği için B8'de değişir; B2–B7
süresince görevler de bugünkü kurala (yalnızca `Active`) uyar.

### 3.6a Gereksinime bağlı görevler

Azure DevOps'ta Task'ın bir User Story'nin altında durması gibi, görev bir gereksinim için yapılabilir (`WorkItem.RequirementId`).

- Bir görev en fazla bir gereksinime bağlanır; gereksinimin sıfır ya da daha fazla görevi olur. Bağlantı isteğe bağlıdır.
- Gereksinim aynı projeden olmalıdır (değilse `400`, `errors.requirementId`: "Gereksinim bulunamadı.").
- Yeni seçilen gereksinim iptal edilmiş olamaz (`400`: "İptal edilmiş gereksinime görev bağlanamaz."). Görev bağlandıktan
  sonra iptal edilen gereksinim görevde kalır; görev formundan kaldırılabilir.
- Gereksinimi görev formundaki **Gereksinim** alanından herkes seçer; görev düzenlemek herkese açık olduğu için yetki aranmaz.
  Gereksinim penceresindeki **Görev ekle** de yalnızca başlıkla yeni görev açar (`POST …/work-items`, `requirementId` dolu).
  Görev listesinde seçilen görevler toplu değişiklikle bir gereksinime bağlanır ya da gereksinimden çıkarılır (3.6).
- **İlerleme** (`RequirementProgressDto`, saklanmaz): `total` iptal edilen ve mükerrer olmayan görevlerin sayısı, `done`
  bunların Tamamlandı olanları. Gereksinim listesinde "1/3", gereksinim penceresinde "1/3 tamamlandı" ve bir çubuk görünür.
- Görev listesinde görevin yanında gereksinimin kodu görünür. Liste süzmesi: `?requirementId=7` (`0` = gereksinimsiz).
- **Göreve dökülmemiş gereksinim:** sayılan görevi olmayan gereksinim. Gereksinim listesinde "Görevi olmayanlar" filtresi
  (`?withoutWorkItems=true`); gösterge panelinde onaylı olanların sayısı ve listesi (docs/dashboard-api.md).
- Değişiklik geçmişinde alan gereksinimin koduyla görünür ("Gereksinim: — → GR-003").

### 3.6 Toplu değişiklik (karar 7d)

Seçilen her göreve **ayrı ayrı** uygulanır. Kurala takılan görev değişmez ve cevapta nedeniyle döner; takılmayanlar kaydedilir.
Tek bir görevin menüden değişmesi de aynı uçtan geçer (tek elemanlı liste). Yetki (403) toplu istekte istisna atmaz, o görevin
nedeni olarak döner; böylece ekran her durumda aynı cevabı işler. Bütün değişiklikler tek transaction'da kaydedilir.

### 3.7 Kim ne yapabilir (özet)

| İş | Kim |
| --- | --- |
| Görev ve aşamaları okumak | Şirketteki herkes |
| Görev eklemek, düzenlemek, sorumlu ve etiket vermek, durumu değiştirmek, belge eklemek ve kaldırmak | Herkes (3.1 ve 3.2 dışında) |
| "Onay gerekir" işaretli görevi Tamamlandı'ya almak, işareti değiştirmek | Onay |
| Bekleme bağlantısı eklemek, kaldırmak | Proje Yönetimi |
| Aşama eklemek, düzenlemek, sıralamak, pasife almak | Proje Yönetimi |
| Etiketleri ve proje şablonlarını yönetmek | Şirket Yöneticisi |
| Yukarıdaki her iş | Şirket Yöneticisi (bütün yetkilere sahiptir) |
| Şablondan proje açmak | Talep açabilen herkes (Talep Açma) |

Yetkiler token'a yazılmaz; servis `LoadAccessAsync` ile okur ve mesajı `PermissionMessages`'tan alır (AGENTS.md Bölüm 8).

### 3.8 Şablondan proje açmak

`POST /projects` isteğine `templateId` eklenir (isteğe bağlı; `PUT` yok sayar). Şablon yoksa ya da pasifse 400 (`errors.templateId`: "Seçilen proje şablonu bulunamadı ya da pasif."). Proje kaydıyla aynı transaction'da: şablonun aşamaları ve
görevleri sırasıyla oluşur, görevler `Backlog` durumunda ve `GRV-001`'den başlayarak numaralanır, bağlantılar kurulur, aktif
etiketler bağlanır. Şablon sonradan değişse de açılmış projeler etkilenmez.

## 4. Uç noktalar

Bütün proje içi uçlarda proje önce okunur (yoksa 404) ve başka projeye ait bir kaydın `Id`'si istenirse kayıt yokmuş gibi
404 döner.

### 4.1 Aşamalar

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /projects/{projectId}/milestones` | Projenin aşamaları, sıralı; her birinde kategori başına görev sayısı | `200` `MilestoneDto[]` |
| `POST /projects/{projectId}/milestones` | Yeni aşama (sona eklenir) | `201` `MilestoneDto` |
| `PUT /projects/{projectId}/milestones/{id}` | Ad, açıklama, hedef tarih | `200` `MilestoneDto` |
| `PUT /projects/{projectId}/milestones/order` | `{ "milestoneIds": [..] }` projenin bütün aktif aşamaları, yeni sırasıyla | `204` |
| `POST /projects/{projectId}/milestones/{id}/deactivate` | Pasife al. İçindeki görevler aşamasız olmaz, aşamada kalır | `204` |
| `POST /projects/{projectId}/milestones/{id}/activate` | Yeniden aktif et | `204` |

Aşama listesi küçük olduğu için sayfalanmaz.

### 4.2 Görevler

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /projects/{projectId}/work-items` | Süzme: `status` (birden fazla), `milestoneId` (`0` = aşamasız), `labelId`, `assigneeId`, `requirementId` (`0` = gereksinimsiz), `q` (kod ya da başlık). Sıra: aşama sırası, sonra görev sırası. `?page&pageSize` | `200` `PagedResult<WorkItemListItemDto>` |
| `GET /projects/{projectId}/work-items/{id}` | Tek görev: sorumlular, etiketler, `waitsFor`, `waitedBy`, ekler | `200` `WorkItemDto` |
| `POST /projects/{projectId}/work-items` | Yeni görev (grubunun sonuna eklenir) | `201` `WorkItemDto` |
| `PUT /projects/{projectId}/work-items/{id}` | Görev formu: başlık, açıklama, aşama, gereksinim, öncelik, termin, sorumlular, etiketler, onay işareti, **durum** | `200` `WorkItemDto` |
| `POST /projects/{projectId}/work-items/bulk` | Toplu değişiklik (3.6) | `200` `BulkResultDto` |
| `PUT /projects/{projectId}/work-items/order` | `{ "milestoneId": 4, "workItemIds": [..] }` bir grubun görevleri yeni sırasıyla. Başka gruptan gelen görev bu gruba taşınır | `204` |

- Liste ekranı (pano) bütün görevleri ister; sayfa boyutu en fazla 100 olduğundan ekran sayfaları sırayla çeker.
- `PUT` formu tek görevde 3.1 ve 3.2'yi istisna olarak uygular (403 / 400).
- Eş zamanlı düzenleme: risklerde olduğu gibi son kaydeden kazanır (`RowVersion` yok); her değişiklik değişiklik geçmişinde görünür.

`POST /work-items/bulk` isteği (verilmeyen alan değişmez):

```json
{
  "workItemIds": [12, 13, 14],
  "status": "InProgress",
  "priority": "High",
  "milestoneId": 4,
  "requirementId": 7,
  "dueDate": "2026-12-20",
  "addAssigneeIds": [7], "removeAssigneeIds": [],
  "addLabelIds": [3], "removeLabelIds": []
}
```

- `milestoneId: 0` aşamadan, `requirementId: 0` gereksinimden çıkarır; `dueDate: null` için `clearDueDate: true` gönderilir.
- Gereksinim isteğin bütününe bir kez bakılır: başka projenin ya da iptal edilmiş gereksinim `400` (`errors.requirementId`, 3.6a).
- Cevap: `{ "updated": ["GRV-012", "GRV-013"], "skipped": [ { "code": "GRV-014", "reason": "Bu görev başlamadan önce şu görevler bitmeli: GRV-003 Kapsam onaylanır" } ] }`.

### 4.2a Görevlerim

Menü → **Görevlerim** (`/my-work-items`): giriş yapan kullanıcıya atanmış görevler, şirketin bütün projelerinden (süreç
iyileştirme önerileri dahil) tek listede. Gösterge panelindeki "Bana atanan görevler" kartı ve listesi buraya gider; panel
yalnızca ilk 10 görevi gösterir.

| Yöntem ve yol | Ne yapar | Cevap |
| --- | --- | --- |
| `GET /api/v1/my-work-items` | Kullanıcının görevleri; sayfalı | `200` `PagedResult<MyWorkItemDto>` |

- **Varsayılan:** bitmemiş (Tamamlandı, İptal Edildi, Mükerrer olmayan) görevler, kayıt alan projelerde (Değerlendirmede,
  Planlandı, Devam Ediyor). `includeFinished=true` bitmiş görevleri ve kapanmış projeleri de ekler.
- **Süzme:** `status` (birden fazla), `overdue=true` (termini geçmiş ve bitmemiş; termini bugün olan gecikmiş sayılmaz),
  `q` (görevin kodu ve başlığı, projenin numarası ve adı; en fazla 100 karakter).
- **Sıra:** bitmemişler önce; gecikenler, sonra termine göre (termini olmayan sonda), sonra proje ve görev koduna göre.
- **Satır:** proje (`id`, `code`, `name`, `kind`, `status`), görevin kodu, başlığı, durumu ve kategorisi, önceliği, termini,
  `isOverdue`, `isBlocked`, `requiresApproval`, aşamanın adı. Satır görevi projenin (ya da önerinin) Görevler sekmesinde açar.
- Ekranda "Göster" seçimi: Açık görevlerim, Gecikenler, Başlanmamışlar, Devam edenler, Tamamlananlar, Tümü; seçim adreste
  (`?show=overdue`).

### 4.3 Bekleme bağlantıları

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `POST /projects/{projectId}/work-items/{id}/waits-for` | `{ "waitsForId": 9 }` bağlantı ekle | `204` |
| `POST /projects/{projectId}/work-items/{id}/waits-for/{waitsForId}/remove` | Bağlantıyı kaldır | `204` |

Projede silme işlemleri `POST …/remove` ya da `…/deactivate` biçimindedir (akış düzenlemedeki gibi); `DELETE` kullanılmaz.

### 4.4 Ekler

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `POST /projects/{projectId}/work-items/{id}/attachments` | `multipart/form-data`, alan adı `file`, tek dosya | `201` `AttachmentDto` |
| `GET /projects/{projectId}/work-items/{id}/attachments/{attachmentId}` | Dosyanın kendisi; `Content-Disposition: attachment; filename*=UTF-8''<FileName>` | `200` dosya |
| `POST /projects/{projectId}/work-items/{id}/attachments/{attachmentId}/remove` | Eki kaldır (13a) | `204` |

Ekler görevin cevabında (`WorkItemDto.attachments`) listelenir; ayrı liste ucu yoktur. Kaldırılmış ek indirilemez (404).
Yeni görev formunda seçilen dosyalar, görev kaydedildikten sonra bu uçla tek tek yüklenir.

### 4.5 Etiketler

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /labels` | Şirketin etiketleri; `?activeOnly=true` | `200` `LabelDto[]` |
| `POST /labels` | Yeni etiket (Şirket Yöneticisi) | `201` `LabelDto` |
| `PUT /labels/{id}` | Ad, renk, aktiflik (Şirket Yöneticisi) | `200` `LabelDto` |

Etiket listesi küçük olduğu için sayfalanmaz.

### 4.6 Proje şablonları

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /project-templates` | Şablonlar (ad, açıklama, aşama ve görev sayısı); `?activeOnly=true` | `200` `ProjectTemplateListItemDto[]` |
| `GET /project-templates/{id}` | Şablonun tamamı (`content` dahil) | `200` `ProjectTemplateDto` |
| `POST /project-templates` | Yeni şablon (Şirket Yöneticisi) | `201` `ProjectTemplateDto` |
| `PUT /project-templates/{id}` | Şablonun tamamını kaydet; aktiflik dahil (Şirket Yöneticisi) | `200` `ProjectTemplateDto` |
| `POST /project-templates/from-project/{projectId}` | `{ "name", "description" }`. Projenin aktif aşamalarından ve iptal edilmemiş görevlerinden yeni şablon (Şirket Yöneticisi); öncelik, onay işareti, etiketler ve aralarındaki bağlantılar alınır, sorumlu, termin ve durum alınmaz. Pasif aşamadaki görev aşamasız gelir | `201` `ProjectTemplateDto` |

#### Yapay zekâ: metinden şablon taslağı

Şirket Yöneticisi iş akışını yazar ya da süreç dokümanını yükler; yapay zekâ aşamaları, görevleri, onay noktalarını ve
bekleme bağlantılarını çıkarır. **Hiçbir şey kaydedilmez:** taslak şablon editörünü doldurur, kişi kontrol edip **Kaydet**'e
basar (diğer yardımcılarla aynı kural, [ai-vision.md](ai-vision.md)).

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `POST /agents/document-text` | Çok parçalı form, alan `file`: `.txt`, `.md` ya da `.docx`, en fazla 10 MB. Metin API'de çıkarılır (paket yok: `.docx` bir zip'tir); dosya saklanmaz ve yapay zekâya gönderilmez. Kişi metni görür, isterse düzeltir | `200` `{ "text", "truncated" }` |
| `POST /agents/template-draft` | `{ "sourceText" }` (en fazla 50000 karakter). Metin, kişisel bilgiler gizlenerek yapay zekâ servisine gönderilir (`POST /v1/template/draft`) | `200` `TemplateDraftDto` |

- **Kim:** İkisi de yalnızca Şirket Yöneticisi (şablonu kaydedebilen kişi); değilse 403.
- **Şirketin anahtarları:** Diğer metin yardımcıları gibi `AiEnabled` ve `AiDataSharingAllowed` ikisi de açık olmalı, aylık
  token sınırı dolmamış olmalı; değilse servis çağrılmadan 503. Kullanım `AiUsage`'a `TemplateDraft` olarak yazılır.
  Ekran düğmeyi `GET /agents/status` → `templateAssistantEnabled` açıksa gösterir.
- **Cevap:** `{ "name", "description", "content": { milestones, workItems, links }, "warnings", "modelName" }`. `content`
  editörün biçimindedir, etiket içermez ve `ProjectTemplateRules.Validate`'ten geçer: anahtarlar `m1`, `w1`… diye yeniden
  verilir, başlıksız görev ve adsız aşama atılır, bilinmeyen öncelik `None` olur, uzun metin sınırda kesilir; kendini
  bekleyen, tekrarlanan, bilinmeyen ya da döngü kuran bağlantı atılır ve `warnings`'e yazılır (`TemplateDraftRules`).
- **Şablonda olmayanlar:** Sorumlu ve süre görevin açıklamasına yazılır; dallanma ve geri dönüş kurulamaz, açıklamaya ve
  `warnings`'e yazılır (istem: `ai/isdlc_ai/prompts/template/from_text.v1.md`).
- **Ekran:** Şablon editörünün üstünde "Yapay zekâ ile oluştur" (`app-template-assistant`). Taslak editördeki aşama ve
  görevlerin yerine geçer; şablon adı ve açıklaması yalnızca boşsa doldurulur. Editör artık görev açıklamasını da gösterir.

| Durum | Kod | Mesaj |
| --- | --- | --- |
| Dosya yok | `400` | "Dosya seçilmelidir." |
| 10 MB'tan büyük | `400` | "Dosya en fazla 10 MB olabilir." |
| Başka dosya türü (`.pdf`, `.doc`…) | `400` | "Yalnızca .txt, .md ve .docx dosyaları okunabilir." |
| Bozuk `.docx` | `400` | "Dosya okunamadı; bozuk ya da farklı biçimde olabilir." |
| Dosyada metin yok | `400` | "Dosyada metin bulunamadı." |
| Şirket Yöneticisi değil | `403` | "Bu işlem için şirket yöneticisi olmalısınız." |

PDF şimdilik okunmaz: metnini çıkarmak bir paket ister (karar bekliyor); PDF'i maskelemeden modele göndermek kişisel bilgi
gizleme kuralını atlar.

#### Akış şemasından şablon (.eddx)

Şirket Yöneticisi Edraw akış şemasını (`.eddx`) yükler ve şablona çevrilecek sayfayı (akışı) seçer. Adımlar, sıraları ve
kararlar **dosyadan okunur**, model yorumlamaz. Yapay zekâ açıksa yalnızca görevleri aşamalara ayırır ve onay gerektirenleri
işaretler. **Hiçbir şey kaydedilmez:** taslak şablon editörünü doldurur, kişi kontrol edip kaydeder. Durum: ekip onayı bekliyor.

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `POST /project-templates/eddx/pages` | Çok parçalı form, alan `file` (`.eddx`, en fazla 10 MB). Dosyanın sayfaları; dosya saklanmaz | `200` `[{ "number", "name", "stepCount" }]` |
| `POST /project-templates/eddx/draft` | Alan `file` ve `page` (sayfa numarası). Sayfanın şablon taslağı | `200` `TemplateDraftDto` (metinden taslakla aynı biçim) |

- **Okuma (`EddxFlow`):** `.eddx` bir zip'tir, her akış `pages/pageN.xml`. Metni olan şekil bir kutudur; eşkenar dörtgen
  (`Diamond`) karar kutusudur. Bağlantı çizgisi (`ConnectLine`) uçlarının yapıştığı şekillerden okunur (`BeginTag` →
  `EndTag`, `Shape104.XTrans`); okun ucundaki adım kuyruğundakini bekler. Paket yok; DTD kapalı, sayfa başına 30 MB sınırı.
- **Taslak (`EddxTemplateRules`, model yok):**
  - **Görevler:** Oklarla bağlı her kutu bir görevdir. Bağlı olmayan kutular (başlık, not, açıklama) alınmaz; sayısı
    `warnings`'e yazılır.
  - **Başlangıç ve bitiş kutuları** ("Başla", "Süreç Tamamlandı"…) alınmaz; öncesi ile sonrası doğrudan bağlanır.
  - **Sıra:** Görevler akış sırasındadır. Bir adım, ona ok gelen bütün adımlardan sonra gelir; aynı anda hazır olanlarda
    sayfada yukarıdaki, sonra soldaki önce.
  - **Kararlar:** Karar kutusu bir görev olur; dalları açıklamasına yazılır ("Karar adımı. Evet → …; Hayır → …").
    Şablonda dallanma yoktur: projede kullanılmayan dalın görevleri İptal Edildi yapılır.
  - **Geri dönüş okları (döngü):** bağlantıya çevrilmez, sayısı uyarıya yazılır.
  - **Onay:** Metninde "onay" geçen adım "Onay gerekir" işaretli gelir (yapay zekâ açıksa onun kararı geçerlidir).
  - **Ad:** Şablon adı sayfanın adıdır; baştaki numara atılır ("4 - TEKLİF" → "TEKLİF").
  - **Son kontrol:** Sonuç `TemplateDraftRules.Clean`'den geçer.
- **Aşamalar (yapay zekâ):** `POST /v1/template/group` (istem `ai/isdlc_ai/prompts/template/group.v1.md`).
  - Servise yalnızca akışın adı ve adımların başlıkları sırayla gider; açıklama, kişi, dosyanın geri kalanı gitmez.
  - Model en fazla 10 aşama önerir ve her adımın aşamasını ve onayını söyler; adım ekleyemez, silemez, sırayı değiştiremez.
  - Şirketin iki anahtarı ve token sınırı diğer metin yardımcılarıyla aynıdır. Kullanım `AiUsage`'a `TemplateDraft`
    olarak yazılır.
  - Servis kapalıysa, şirket izin vermiyorsa ya da çağrı başarısızsa taslak aşamasız gelir ve nedeni `warnings`'e yazılır;
    dosyanın akışı hiçbir durumda kaybolmaz.
- **Ekran:** Şablon editörünün üstünde "Akış şemasından aktar" (`app-template-import`). Yapay zekâ kapalıyken de görünür.
  - Dosya seçilince akış içeren sayfalar listelenir (kapak ve liste sayfaları gösterilmez).
  - "Aktar" taslağı editöre koyar: aşama ve görevlerin yerine geçer; şablon adı ve açıklaması yalnızca boşsa doldurulur.

| Durum | Kod | Mesaj |
| --- | --- | --- |
| Dosya yok | `400` | "Dosya seçilmelidir." |
| `.eddx` değil | `400` | "Yalnızca Edraw akış şeması (.eddx) yüklenebilir." |
| Zip değil ya da bozuk | `400` | "Dosya okunamadı; Edraw (.eddx) akış şeması seçin." |
| Dosyada sayfa yok / seçilen sayfa yok | `400` | "Dosyada akış sayfası bulunamadı." / "Dosyada bu sayfa yok." |
| Sayfada oklarla bağlı adım yok | `400` | "Bu sayfada oklarla bağlı adım yok; başka bir sayfa seçin." |
| Şirket Yöneticisi değil | `403` | "Bu işlem için şirket yöneticisi olmalısınız." |

### 4.7 Projenin durumu (B8)

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `PUT /projects/{projectId}/status` | `{ "status": "Active" }` (3.4). `Postponed` ve `Rejected` bu uçla verilemez (400) | `200` `ProjectDto` |
| `POST /projects/{projectId}/reject` | Ret formu; bugünkü `process/reject`'in yerine | `200` `ProjectDto` |
| `POST /projects/{projectId}/postpone` | Erteleme formu; bugünkü `process/postpone`'un yerine | `200` `ProjectDto` |
| `POST /projects/{projectId}/resume` | `Postponed` ya da `Rejected`'den geri al (`{ "status": "UnderReview" }` gibi hedef durumla) | `200` `ProjectDto` |
| `GET /projects/{projectId}/request-decisions` | Değişmez | |

`GET /projects` listesine `status` (birden fazla) süzmesi gelir; ekrandaki **Talepler** sekmesi `status=UnderReview`,
**Aktif** sekmesi `status=Planned&status=Active` ister. Bugünkü `mode=requests|projects` kalkar.

## 5. DTO'lar

Alan adları JSON'daki gibidir; tarih ve enum biçimi AGENTS.md Bölüm 7'deki gibi.

- **`WorkItemListItemDto`:** `id`, `code`, `title`, `status`, `statusCategory`, `priority`, `dueDate`, `milestoneId`,
  `sortOrder`, `requiresApproval`, `isBlocked`, `assignees` (`{ id, fullName }`), `labels` (`{ id, name, color }`),
  `attachmentCount`.
- **`WorkItemDto`:** listedekiler + `description`, `waitsFor`, `waitedBy` (`{ id, code, title, status }`), `attachments`,
  `completedAt`, `canceledAt`, denetim alanları (`createdAt`, `createdBy`, `updatedAt`, `updatedBy`).
- **`SaveWorkItemDto`** (ekle ve form): `title` (zorunlu), `description`, `milestoneId`, `priority`, `dueDate`,
  `assigneeIds`, `labelIds`, `requiresApproval`; formda ayrıca `status`.
- **`MilestoneDto`:** `id`, `name`, `description`, `targetDate`, `sortOrder`, `isActive`, `counts`
  (`{ waiting, notStarted, started, completed, canceled }`).
- **`AttachmentDto`:** `id`, `fileName`, `contentType`, `sizeBytes`, `createdAt`, `createdBy`.
- **`LabelDto`:** `id`, `name`, `color`, `isActive`.
- **`ProjectTemplateDto`:** `id`, `name`, `description`, `isActive`, `content` (Bölüm 2'deki biçim).
- **`BulkResultDto`:** `updated` (kod listesi), `skipped` (`{ code, reason }` listesi).

## 6. Dosya depolama (B3)

| Konu | Kural |
| --- | --- |
| Arayüz | `IFileStorage` (`Isdlc.Application/Common/Interfaces/`): `SaveAsync(stream, key)`, `OpenReadAsync(key)`, `ExistsAsync(key)`. Kaldırma dosyayı silmez, yalnızca kayıt işaretlenir |
| Lokal uygulama | `LocalFileStorage` (`Isdlc.Infrastructure/Storage/`). Kök klasör `Storage:RootPath`; boşsa API'nin çalıştığı yerde `App_Data/files`. Klasör ve `App_Data/` `.gitignore`'a eklenir |
| Anahtar | `{tenantId}/work-items/{workItemId}/{guid}{uzantı}`. Kullanıcının dosya adı yola hiç girmez; böylece `../` gibi adlar zarar veremez |
| Türler | Uzantı ve içerik türü birlikte: `.pdf` (`application/pdf`), `.docx`, `.xlsx` (OpenXML türleri), `.doc` (`application/msword`), `.xls` (`application/vnd.ms-excel`). Tarayıcı `application/octet-stream` gönderirse uzantıya bakılır. Diğerleri 400 |
| Boyut | En fazla 100 MB (`[RequestSizeLimit]` ve `[RequestFormLimits]`, ses kaydı ucundaki gibi). Boş dosya reddedilir |
| İndirme | Yalnızca API üzerinden. Kayıt global filtreden geçerek okunur, yani başka şirketin eki 404 döner |
| Testler | Testler geçici bir klasör kullanan `LocalFileStorage` ile çalışır ve sonunda klasörü siler |

## 7. Bildirimler

`INotificationService.NotifyUsersAsync` ile; kimse kendi işlemi için bildirim almaz (bugünkü kural).

| Olay | Kime | Metin |
| --- | --- | --- |
| Göreve sorumlu eklendi | Eklenen kişi | "GRV-012 Kapsam onaylanır görevine sorumlu olarak eklendiniz." |
| Beklenen görevlerin hepsi bitti (`WorkItemRules.CanStartNow`) | Bekleyen görevin sorumluları | "GRV-013 Teklif hazırlanır görevi artık başlayabilir." |
| "Onay gerekir" işaretli görev İncelemede'ye geçti | Şirkette Onay yetkisi olanlar (`NotifyPermissionAsync`) | "GRV-012 Kapsam onaylanır görevi onayınızı bekliyor." |

## 8. Değişiklik geçmişi ve zaman çizelgesi

- Görevin değişiklik geçmişi, `AuditLogs`'ta o göreve ve ilişki satırlarına ait kayıtlardır. Ekranda alan adları Türkçe
  (`audit-labels.ts`'e eklenir): durum, öncelik, aşama, termin, sorumlu eklendi / çıkarıldı, etiket eklendi / çıkarıldı,
  bekleme bağlantısı eklendi / kaldırıldı, belge eklendi / kaldırıldı, onay işareti.
- Projenin zaman çizelgesi (`TimelineService`) adım kayıtları yerine görev durum değişikliklerini ve proje durum
  değişikliklerini gösterir (B8).

## 9. Diğer modüllerdeki değişiklikler (B8)

| Yer | Bugün | Faz 8'de |
| --- | --- | --- |
| Gösterge paneli | Bekleyen talepler ve aktif projeler mevcut aşamaya göre; kişinin bekleyen adımları | Talepler `UnderReview`, aktif projeler `Planned` + `Active`; geciken proje `DueDate` geçmiş ve kategorisi `Completed`/`Canceled` olmayan; aşama dağılımı yerine görev kategorilerinin dağılımı |
| Ekip iş yükü (`ITeamWorkloadService`) | Kişi başına açık konu ve bekleyen adım | Kişi başına açık konu ve **açık görev** (sorumlusu olduğu, kategorisi `Completed`/`Canceled` olmayan) |
| Kişi profili | Bekleyen adımlar | Açık görevler |
| Genel arama | Projeler, öneriler, proje içi kayıtlar | + görevler (kod ya da başlık) |
| Kayıt bağlantısı | Sekmeler `open-issues`, `risks`, `requirements`, `meetings` | + `work-items` (`/projects/14?tab=work-items&id=12`) |
| Yapay zekâ bağlamı | Projenin mevcut adımı | Projenin durumu ve açık görevlerin başlıkları |
| Soru setleri | İş tipi + talep kaynağı | Yalnızca talep kaynağı (B6) |
| Süreç İyileştirme | Akışın `Improvement` kullanımı | Kaldırıldı (`RemoveProcessImprovements`); eski öneriler normal proje |

## 10. Kaldırılanlar (B8)

**Tablolar:** `ProcessFlows`, `ProcessStages`, `ProcessSteps`, `ProcessStepJumps`, `StepRecords`, `DocumentTypes`,
`ProjectDocuments`.

**Kolonlar:** `Projects.ProcessFlowId`, `CurrentStepId`, `RequiresOffer`, `RequiresNda`; `Questions.WorkType` (B6).

**Uç noktalar:** `process-flows/*`, `process-stages/*`, `process-steps/*`, `projects/{id}/process*`,
`projects/{id}/step-records`, `projects/{id}/documents*`, `document-types`.

**Backend:** `Isdlc.Domain/Process`, `Isdlc.Application/Process`, `Isdlc.Domain/Documents`, `Isdlc.Application/Documents`,
`ProcessFlowsController`, `ProjectProcessController`, doküman controller'ı; `ITenantTemplates`'in akış ve doküman türü
kopyalaması; `PermissionPresets`'teki unvan setleri önce yeni üç yetkiye göre yeniden yazıldı (B9), sonra tamamen kaldırıldı: rol ya da hazır
set yoktur.

**Seed:** `Seed/flows/*.json`, `Seed/document-types.json`. Soru setleri yeni şirkete kopyalanmaz; Ithinka'nınkiler kalır.

**Frontend:** `features/process`, `features/documents`, Süreç Kütüphanesi menüsü ve `/process-library*` yolları, proje
detayındaki Süreç ve Dokümanlar sekmeleri, `requests` listesi (Projeler'in Talepler sekmesi olur; eski adres oraya yönlenir, `/requests/new` kalır), talep formundaki teklif ve NDA alanları.

**Testler:** `Process/` ve `Documents/` klasörleri; `TestProjects.CreateAsync(database, "4.7")` gibi adım isteyen yol.

**Migration verisi:** Gerçek veri yok. `Active` projeler, mevcut adımları proje aşamasından önceyse `UnderReview`, değilse
`Active` olur; diğer durumlar aynı kalır. Akış ve doküman tabloları verisiyle birlikte kalkar. Ithinka'nın örnek projeleri
geliştirme ortamında yeniden seed edilir (B7).

**Belgeler:** `process-api.md`, `requirements-documents-api.md`'nin doküman bölümü, `configurability.md`'nin akış
bölümleri (4, 5, 7) kaldırılır ya da "kaldırıldı (Faz 8)" notu alır (B11).

## 11. Hata mesajları (yeni)

| Durum | Kod | Mesaj |
| --- | --- | --- |
| Beklenen görevler bitmemiş | 400 | "Bu görev başlamadan önce şu görevler bitmeli: GRV-003 Kapsam onaylanır" |
| Onay gerekir, yetki yok | 403 | `PermissionMessages.ForCompletingWorkItem` |
| İşareti değiştirme, yetki yok | 403 | `PermissionMessages.ForApprovalFlag` |
| Bağlantı, yetki yok | 403 | `PermissionMessages.ForWorkItemLinks` |
| Görev kendini bekliyor | 400 | "Görev kendini bekleyemez." |
| Başka projenin görevi | 400 | "Görev yalnızca aynı projedeki görevleri bekleyebilir." |
| Bağlantı zaten var | 400 | "Bu görev zaten GRV-003 görevini bekliyor." |
| Döngü | 400 | "Bu bağlantı döngü oluşturur: GRV-003 zaten bu görevi bekliyor." |
| Aşama, yetki yok | 403 | "Aşama eklemek ve düzenlemek için «Proje Yönetimi» yetkisi gerekir. Şirket yöneticinizden isteyin: …" |
| Pasif aşamaya görev | 400 | "Pasif aşamaya görev eklenemez." (`errors.milestoneId`) |
| Sorumlu aktif kullanıcı değil | 400 | "Seçilen kişi şirketin aktif bir kullanıcısı değil." (`errors.assigneeIds`) |
| Pasif etiket | 400 | "Pasif etiket göreve verilemez." (`errors.labelIds`) |
| Desteklenmeyen dosya | 400 | "Yalnızca PDF, Excel ve Word dosyaları eklenebilir." |
| Dosya çok büyük | 400 | "Dosya en fazla 100 MB olabilir." |
| Boş dosya | 400 | "Dosya boş." |
| Etiket adı kullanılıyor | 409 | "Bu adla bir etiket zaten var." |
| Şablon adı kullanılıyor | 409 | "Bu adla bir proje şablonu zaten var." |
| Proje durumu, yetki yok | 403 | `PermissionMessages` ile, gereken yetkinin adıyla (3.4) |
| Ret / erteleme bu uçla | 400 | "Reddetmek ve ertelemek için Reddet ve Ertele düğmeleri kullanılır." |
| Proje kayıt almıyor | 409 | "Proje bu durumda kayıt almıyor; kayıt eklenemez veya değiştirilemez." (`ProjectAccess.NotWritableMessage`, B8) |

## 12. Testler

- **Saf kurallar:** `WorkItemRulesTests` (yapıldı, #202); `ProjectStatusRules` bütün geçişler × yetkiler (B8).
- **Servis testleri** (`[Collection("Database")]`): görev ekleme ve kod sırası; form ve toplu değişiklikte 3.1 / 3.2'nin sırası
  (önce 403, sonra 400); toplu değişiklikte takılan ve takılmayan görevlerin birlikte cevabı; bağlantı kuralları; aşama
  pasife alma; şablondan proje açma (görev, bağlantı, etiket sayıları; pasif etiket atlanır); bildirimler
  (`RecordingNotificationService`).
- **Dosyalar:** tür ve boyut kontrolü, kaldırılan ekin indirilememesi, anahtarın kullanıcı adını içermemesi.
- **Şirket ayrımı** (`Tenants/`, B10): A şirketinin görevi, aşaması, etiketi, şablonu ve eki B'de görünmez; B, A'nın ekini
  indiremez; B'nin kullanıcısı A'nın görevine sorumlu olamaz, A'nın etiketi B'nin görevine bağlanamaz.
- **Test yardımcısı** (B2): `TestProjects.CreateAsync(database)` adımsız bir proje kurar; `TestWorkItems.CreateAsync(...)`
  görev açar. Adım isteyen yol B8'de kalktı; durum `TestProjects.CreateAsync(database, ProjectStatus.UnderReview)` ile verilir.

## 13. AGENTS.md'ye taşınacaklar

Bu PR (B1) modül tablosuna `WorkItems`'ı ve alan sözlüğüne yeni kavramları ekler. Geri kalanları her iş kendi PR'ında taşır:
- **B2:** Bölüm 9'a `TestProjects.CreateAsync(database)` ve `TestWorkItems`.
- **B3:** Bölüm 8'e dosya depolama (`IFileStorage`, `Storage:RootPath`, dosyanın yalnızca API'den indirilmesi).
- **B6 (yapıldı):** Bölüm 6'daki iş tipi (`WorkType`) satırı kalktı.
- **B8 (yapıldı):** Bölüm 1'deki proje tanımı ("ISDLC sürecini yöneten…") ve Bölüm 3'teki `Process`, `Documents` satırları; Bölüm 6'da
  akış, adım, adım kaydı, ön koşul, atlama kuralı, doküman ve `ProcessFlow` satırları kalkar, `ProjectStatus` yeni durumlarla
  yazılır; Bölüm 8'de Seed (şirkete akış kopyalanmaz) ve "yalnızca aktif projede" kuralı (3.5); Bölüm 9'da adım isteyen
  test yardımcısı ve `TestProjects.SatisfyAsync`.
- **B9:** Bölüm 6'daki yetki satırı üç yetkiyle; "Yalnızca akış işleri için istenir" cümlesi Bölüm 3.7'deki tabloyla değişir.

## 14. Açık konular

1. **Onay:** Bu belge Erva ve Baran'ın onayını bekliyor.
2. **Açıklama biçimi:** Görev açıklaması bu fazda düz metin. Linear'daki gibi biçimli metin (kalın, liste, bağlantı)
   istenirse ayrı iş olur.
3. ~~**Yetki adları (B9)**~~ Kapandı (3 Aralık 2026): ekran adları **Analiz**, **Proje Yönetimi**, **Onay** olur. Bugünkü
   "Analiz adımları", "Proje yönetimi adımları", "Onay ve karar" adları adım kavramıyla birlikte kalkar (`PermissionNames.ToDisplayName`,
   B9). Hata mesajları da yeni adları kullanır: "Bu görevi tamamlamak için «Onay» yetkisi gerekir." 9 Aralık 2026'da
   **Analiz** adı **Talep Açma** oldu; yetki yalnızca talep açmayı sağlar (kod adı `Analysis` aynı kaldı).
