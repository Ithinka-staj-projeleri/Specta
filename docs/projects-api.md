# Projects Modülü — API Sözleşmesi

Talep kaydı, proje listesi ve proje detayı. Veri modeli: [data-model.md](data-model.md) → `Project`.
Durum: **onaylandı** (5 Kasım 2026). Faz 4 değişiklikleri (D1, aşağıda "Talep Kayıt Formu'na uyum"): **onaylandı ve uygulandı** (12 Kasım 2026). Sorumlu: Dide.
**Faz 8 (B8, B9):** Akış kalktı. Yeni kayıt `UnderReview` (Değerlendirmede) açılır, durumu proje durumu uçlarıyla değişir
([work-items.md](work-items.md) → 3.4, 4.7); projedeki iş görevlerle yürür. `requiresOffer` (karar 15d) ve `requiresNda`
(15e) kalktı; şirket isterse talep formuna kendi alanı olarak ekler. Talebi **Analiz** yetkisi olan açar. Aşağıdaki Faz 4
kararlarından değişenlerin üstü çizildi, yanına bugünkü kural yazıldı.

Bütün uç noktalar AGENTS.md'deki ortak kurallara uyar: `/api/v1/` öneki, enum'lar metin, tarihler UTC / ISO 8601
(`DateOnly` alanları `2026-11-05` biçiminde), hatalar `ProblemDetails`, listeler `items` + `totalCount`,
JSON alanları camelCase, doğrulama hataları `errors.<alanAdı>` altında Türkçe.

## Ekip kararları

| # | Soru | Karar |
| --- | --- | --- |
| 1 | Talebi kim açabilir, kim düzenleyebilir? | ~~Yalnızca İş Analisti~~ Faz 7–8: **Analiz** yetkisi olan talep açar (diğerleri 403). Düzenleme: giriş yapmış her aktif kullanıcı |
| 2 | Kapanmış (aktif olmayan) projenin temel bilgileri düzenlenebilir mi? | Hayır, 409. Faz 8: yalnızca kayıt alan durumlarda (`UnderReview`, `Planned`, `Active`) düzenlenir; proje kayıtlarındaki kuralla aynı |
| 3 | Prototipteki "Talepler" ve "Projeler" menüleri ayrı mı kalacak? | ~~Tek liste, `phase` filtresiyle~~ Faz 8 (karar 17): menüde yalnızca **Projeler**; sayfanın sekmeleri **Talepler** (`status=UnderReview`), **Aktif** (`status=Planned&status=Active`) ve **Tümü** |
| 4 | Liste sütunları ve filtreler yeterli mi? | Evet: aşağıdaki `ProjectListItemDto` ve filtreler |
| 5 | Formdaki kullanıcı listesi (`GET /users`) kimde? | Dide yazar (`Identity` modülünün klasöründe); Baran onayladı |

## Faz 8'de değişen kurallar

- Yeni talep **`UnderReview`** (Değerlendirmede) açılır; akış ve adım yoktur. İsteğe bağlı `templateId` verilirse şirketin
  proje şablonunun aşama ve görevleri projeye eklenir ([work-items.md](work-items.md) → 3.8).
- `Status` yalnızca proje durumu uçlarıyla değişir (aşağıda); `Level`'i **yalnızca `Assessment`** değiştirir.
  `PUT /projects/{id}` ikisini de almaz.
- `Priority` hiçbir uçla değişmez: eskiden akış verirdi. Açık konular 4.

## Talep Kayıt Formu'na uyum (Faz 4, D1)

Kaynak: şirketin Talep Kayıt Formu (ISDLC-Form-Analiz-002, v2.0) ve Proje Kayıt Listesi (ISDLC-Form-PM-032).
Kararlar: [phase-4-plan.md](phase-4-plan.md) → Alınan kararlar.

**Formdaki alanlar ve API karşılıkları:**

| Formdaki alan | API alanı | Değişiklik |
| --- | --- | --- |
| Proje No | `code` | `"ISDLC-2026-014"` yerine düz sayı: `"14"` (aşağıda "Proje No") |
| Proje Adı | `name` | — |
| Talep Tarihi | `requestDate` | `startDate` bu adı alır (aşağıda) |
| Talep Sahibi (Firma / Birim) | `customerName` | Yalnızca ekrandaki etiket değişir |
| Talebi İleten Kişi | `requesterName` | Yalnızca ekrandaki etiket değişir |
| İletişim (E-posta / Telefon) | `requesterContact` | **Yeni**, isteğe bağlı |
| Talebi Kayıt Altına Alan Kişi | `createdBy` | Yeni alan yok: talebi sisteme giren kişi zaten tutuluyor |
| Talep Açıklaması | `description` | — |
| Talep Kanalı | `requestChannel`, `requestChannelOther` | `Written` / `Verbal` yerine formdaki dört seçenek: `Email`, `Phone`, `Meeting` (Toplantı), `Other` (Diğer). "Diğer" seçilince ne olduğu `requestChannelOther`'a yazılır |
| Talep Kaynağı | `source` | Formda iki seçenek: `Internal` (Kurum İçi Talepler), `External` (Dış Talepler (Müşteri)). `Affiliated` (İlişkili şirket) soru bankasının üçüncü alt kategorisi olarak API'de kalır, talep formunda sunulmaz |
| Notlar | `notes` | **Yeni**, isteğe bağlı |
| ~~Teklif hazırlanacak mı (akış)~~ | ~~`requiresOffer`~~ | Faz 8'de kalktı (karar 15d) |

Formda olmayan `requestType`, `ownerId` ve `dueDate` aynen kalır.

**Kararlar:**

| # | Konu | Karar |
| --- | --- | --- |
| D1-1 | `startDate` ne olacak? | **`requestDate` (Talep tarihi)** olur. Kayıt bir talep olarak açıldığı için "başlangıç" o talebin tarihidir. Kolon yeniden adlandırılır, veri korunur |
| D1-2 | Talebi kayda alan kişi ayrı alan mı? | Hayır. Kaydı açan kişi `createdBy` olarak zaten tutuluyor ve detayda "Talebi kayda alan" etiketiyle gösterilir |
| D1-3 | ~~Talep kaynağı ve teklif bilgisi sonradan değiştirilebilir mi?~~ | Faz 8: akış ve teklif bilgisi kalktı; talep kaynağı kayıt alan projede her zaman değiştirilebilir |
| D1-4 | Mevcut kayıtlar | Migration çevirir: kod `ISDLC-2026-014` → `14`, kanal `Written` → `Email`, `Verbal` → `Phone` |
| D1-5 | Form düzeni | Talep formu ve proje detayı, Talep Kayıt Formu'nun alanlarını **aynı sırada ve aynı adlarla** gösterir. Formda olmayan alanlar (talep türü, sorumlular, bitiş tarihi) **yeni talep formunda gösterilmez**; düzenleme ekranında ve detayda ayrı bir bölümdedir. Yeni talepte ekran şunları gönderir: talep türü `NewProject`, sorumlu talebi açan kişi, diğerleri boş. API kuralları değişmez. Kanal kararı (phase-4-plan.md) belgeye göre güncellendi: dört seçenek |

## Ek geliştirme (Faz 4, D3)

Kaynak: şirketin ek geliştirme süreci — "Talep alınır ve projeyle ilişkilendirilir. Proje Kayıt Listesi'nden talebin
ait olduğu proje bulunur." Talep, yeni projeyle **aynı formdan** girer; fark, hangi projeye ait olduğunun seçilmesidir.

| # | Konu | Karar |
| --- | --- | --- |
| D3-1 | Nereden açılır? | Talepler → Yeni talep. Formun başında "Talep neyle ilgili?": **Yeni yazılım projesi** / **Mevcut projeye ek geliştirme**. Ek geliştirmede "İlgili proje" seçilir. Projenin "Ek Geliştirmeler" sekmesindeki "Yeni ek geliştirme" düğmesi aynı formu o proje seçili açar (`/requests/new?parentProjectId=14`) |
| D3-2 | Ne kaydedilir? | Ana projeye bağlı **ayrı bir kayıt** (`Project.ParentProjectId`), türü `Request`, durumu `UnderReview`. Kendi görevleri, seviyesi, riskleri ve sekmeleri olur. Talep türü `AdditionalModule` (ekranda "Ek geliştirme") |
| D3-3 | Numarası | Ana projenin Proje No'su + proje içinde sıra: `14 / EG-01`, `14 / EG-02`. Yeni Proje No almaz; Proje No sırasını etkilemez. Sıra 99'dan sonra büyümeye devam eder (`EG-100`) |
| D3-4 | Hangi projeye açılabilir? | Yalnızca **yeni yazılım projesine** (türü `Request`, ek geliştirme olmayan) ve proje **kabul edilmişse** (Faz 8: `Planned`, `Active`) ya da **tamamlanmışsa** (`Closed`). Değerlendirmedeki, ertelenmiş, reddedilmiş, kaybedilmiş, yönlendirilmiş bir kayda ve bir ek geliştirmenin kendisine açılamaz (400) |
| D3-5 | Sonradan değişir mi? | Hayır. Yeni proje ek geliştirmeye, ek geliştirme yeni projeye çevrilemez; ait olduğu proje değiştirilemez (400) |
| D3-6 | Nerede görünür? | Proje listesinde ana projesinin hemen önünde (`14 / EG-02`, `14 / EG-01`, `14`), kendi durumunun sekmesinde; ana projenin "Ek Geliştirmeler" sekmesinde; Proje No ile arama ana projeyi ve ek geliştirmelerini bulur |


- **Okuma:** giriş yapmış her kullanıcı.
- **Talep açma:** **Analiz** yetkisi olan aktif kullanıcı (karar 1). Diğerleri 403 alır.
- **Güncelleme:** giriş yapmış her aktif kullanıcı (karar 1), yalnızca kayıt alan projede (karar 2).
- **Durum:** yalnızca durum uçlarıyla; kim neyi değiştirir [work-items.md](work-items.md) → 3.4'te (Tamamlandı'ya alma ve
  geri açma Proje Yönetimi, reddetme / erteleme / geri alma Onay, gerisi herkes).
- **Silme yok.** Yanlış açılmış talep Talep Ret / Erteleme Formu ile reddedilir (`POST /projects/{id}/reject`, Onay).
- **Eş zamanlı düzenleme:** İstemci `rowVersion` göndermez; temel bilgilerde son kaydeden kazanır, her değişiklik
  denetim kaydında görünür (proje kayıtlarıyla aynı kural). `Project.RowVersion` aynı anda yapılan iki kaydı
  yakalamaya devam eder (409).

## Uç noktalar

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /projects` | Proje listesi (filtreli, sayfalı) | `200` `PagedResult<ProjectListItemDto>` |
| `GET /projects/{projectId}` | Proje detayı | `200` `ProjectDto` |
| `GET /projects/{projectId}/summary` | Proje özeti (Faz 5 · F1; aşağıda) | `200` `ProjectSummaryDto` |
| `POST /projects` | Yeni talep | `201` `ProjectDto` (`Location: /api/v1/projects/{id}`) |
| `PUT /projects/{projectId}` | Temel bilgileri güncelle | `200` `ProjectDto` |
| `PUT /projects/{projectId}/status` | Durumu değiştir (Faz 8) | `200` `ProjectDto` |
| `POST /projects/{projectId}/reject`, `…/postpone`, `…/resume` | Talep Ret / Erteleme Formu, geri alma (Faz 8) | `200` `ProjectDto` |
| `GET /projects/{projectId}/request-decisions` | Projenin Ret / Erteleme Formları, yeniden eskiye | `200` `RequestDecisionDto[]` |
| `GET /users` | Formdaki kişi seçimi için kullanıcı listesi (karar 5) | `200` `UserLookupDto[]` |

Durum uçlarının gövdeleri ve kuralları: [work-items.md](work-items.md) → 4.7.

**Liste filtreleri** (hepsi isteğe bağlı):

| Parametre | Açıklama |
| --- | --- |
| `status` | `ProjectStatus`, birden fazla verilebilir: `?status=Planned&status=Active` |
| `search` | Proje No (birebir: `14`, 114'ü bulmaz; ek geliştirmeleri `14 / EG-01` de bulunur) ya da proje adında veya talep sahibinde (firma / birim) geçen metin (büyük/küçük harf duyarsız) |
| `personId` | Kişinin çalıştığı projeler ("Tüm kişiler" filtresi): sorumlusu olduğu, görev atandığı ya da açık konunun sorumlusu olduğu projeler (`ProjectPeople.WorksOn`; görev bitmiş, konu kapanmış olsa da) |
| `parentProjectId` | Yalnızca bu projenin ek geliştirmeleri ("Ek Geliştirmeler" sekmesi) |
| `acceptsAddOns` | `true`: yalnızca ek geliştirme açılabilecek projeler (formdaki "İlgili proje" listesi; karar D3-4) |
| `page`, `pageSize` | Sayfalama |

**Sıralama:** en yeni proje önce (Proje No azalan); ek geliştirmeler ana projesinin hemen önünde, yeniden eskiye.

## DTO'lar

### Okuma

```jsonc
// ProjectListItemDto
{
  "id": 1,
  "code": "14",                                     // Proje No
  "name": "Saha Servis Mobil Uygulaması",
  "customerName": "Anadolu Enerji A.Ş. (örnek)",   // Talep sahibi (firma / birim)
  "requestType": "NewProject",
  "status": "Active",
  "statusCategory": "Started",                      // saklanmaz, durumdan (karar 17a)
  "workItems": { "total": 14, "completed": 5 },     // görevler; İptal Edildi ve Mükerrer sayılmaz
  "owner": { "id": 1, "fullName": "Elif Yılmaz" },  // Sorumlu; atanmadıysa null
  "level": 3,           // seviye belirlenmediyse null
  "priority": "High",   // verilmediyse null (Faz 8'de değiştiren uç yok; Açık konular 4)
  "requestDate": "2026-09-01",
  "dueDate": "2027-02-07"
}

// ProjectDto = ProjectListItemDto alanları +
{
  "description": "Saha teknisyenlerinin iş emirlerini mobilde alması...",
  "parentProject": null,                               // ek geliştirmede { "id": 1, "code": "14", "name": "…" }
  "source": "External",
  "requestChannel": "Email",
  "requestChannelOther": null,                         // yalnızca "Other" kanalında dolu
  "requesterName": "Saha Operasyon Müdürü",          // Talebi ileten kişi
  "requesterContact": "saha.operasyon@ornek.com",     // girilmediyse null
  "notes": null,                                       // girilmediyse null
  "kind": "Request",                                   // Request ya da Improvement (karar 16)
  "customValues": { "bolge": "Ege" },                  // şirkete özel alanlar (Faz 7 · A6)
  "createdBy": { "id": 1, "fullName": "Elif Yılmaz" },      // Talebi kayda alan
  "createdAt": "2026-09-01T09:00:00Z",
  "updatedAt": null
}

// UserLookupDto — GET /users?permission=Analysis (yalnızca aktif kullanıcılar, ada göre sıralı)
{ "id": 1, "fullName": "Elif Yılmaz", "permissions": ["Analysis"] }
```

### Yazma

```jsonc
// CreateProjectDto (POST) ve UpdateProjectDto (PUT) — aynı alanlar
{
  "name": "Bayi Sipariş Portalı",
  "description": "Bayilerin sipariş vermesi ve durumunu takip etmesi.",
  "source": "External",
  "requestChannel": "Email",
  "requestChannelOther": null,           // "Other" seçilince zorunlu
  "requestType": "NewProject",
  "parentProjectId": null,               // ek geliştirmede ait olduğu proje (requestType: "AdditionalModule")
  "customerName": "Ege Gıda Dağıtım Ltd.",
  "requesterName": "Satış Direktörü",
  "requesterContact": "0232 000 00 00",   // isteğe bağlı
  "notes": null,                          // isteğe bağlı
  "customValues": {},                     // şirkete özel alanlar
  "templateId": 3,                        // yalnızca POST, isteğe bağlı: proje şablonu (Faz 8 · B7)
  "ownerId": 1,               // Sorumlu, isteğe bağlı
  "requestDate": "2026-11-05",
  "dueDate": "2027-03-01"     // isteğe bağlı
}
```

| Alan | Kural |
| --- | --- |
| `name` | Zorunlu, en fazla 200 karakter |
| `description` | Zorunlu, en fazla 2000 karakter |
| `source`, `requestChannel`, `requestType` | Zorunlu |
| `parentProjectId` | `requestType = AdditionalModule` ise zorunlu, değilse boş olmalı (400). Proje karar D3-4'e uymalı. PUT'ta mevcut değerle aynı gönderilir (D3-5) |
| `requestChannelOther` | `requestChannel = Other` ise zorunlu, en fazla 200 karakter; diğer kanallarda saklanmaz (`null`) |
| `customerName`, `requesterName` | Zorunlu, en fazla 200 karakter |
| `requesterContact` | İsteğe bağlı, en fazla 200 karakter (e-posta ya da telefon; biçim kontrol edilmez) |
| `notes` | İsteğe bağlı, en fazla 2000 karakter |
| `templateId` | İsteğe bağlı, yalnızca POST'ta okunur; şirketin aktif şablonu olmalı (`errors.templateId`) |
| `ownerId` | Sorumlu; isteğe bağlı. Şirketin aktif bir kullanıcısı olmalı, yetki aranmaz (400 "Seçilen kişi aktif bir kullanıcı değil.") |
| `requestDate` | Zorunlu (form bugünü önerir) |
| `dueDate` | İsteğe bağlı; `requestDate`'ten önce olamaz |

Metin alanlarının başındaki ve sonundaki boşluklar kırpılır; yalnızca boşluktan oluşan metin "girilmemiş" sayılır
(isteğe bağlı alanlarda `null` olarak saklanır).

### Proje No

Düz bir sıra numarası: `1`, `2`, `3`… Yeni talep, **şirketin talep ve projelerinin (`Kind = Request`) en büyük numarası + 1**'i alır;
yıl değişince sıfırlanmaz. Numara bir kez verilir, değişmez. JSON'da ve veritabanında metin olarak tutulur (`"code": "14"`),
çünkü ek geliştirmeler (D3) ana projenin numarasıyla gösterilir (`14 / EG-01`).

Süreç iyileştirme önerileri bu sırayı kullanmaz; kendi kodlarını alır (`SI-001`, [process-improvement-api.md](process-improvement-api.md)).

İki talep aynı anda aynı numarayı alırsa (`Code` benzersiz) sunucu yeni numarayla **kendisi tekrar dener** (en fazla 3 kez);
yine olmazsa 409 döner. Açık konulardan farkı: talep formu uzun olduğu için kullanıcıdan tekrar göndermesi istenmez.

## Hata durumları

| Durum | Kod | Örnek `detail` |
| --- | --- | --- |
| Proje bulunamadı | `404` | "Proje bulunamadı." |
| Analiz yetkisi olmayan biri talep açmaya çalıştı | `403` | "Talep açmak için «Analiz» yetkisi gerekir. Şirket yöneticinizden isteyin: Mert Kaya." |
| Alanlar geçersiz | `400` | `errors.name`: "Proje adı zorunludur." |
| "Diğer" kanalı yazılmadı | `400` | `errors.requestChannelOther`: "Diğer talep kanalı yazılmalıdır." |
| Seçilen şablon yok ya da pasif | `400` | `errors.templateId`: "Seçilen proje şablonu bulunamadı ya da pasif." |
| Ek geliştirmede proje seçilmedi | `400` | `errors.parentProjectId`: "Ek geliştirmenin ait olduğu proje seçilmelidir." |
| Ek geliştirme açılamayacak proje | `400` | "Ek geliştirme yalnızca kabul edilmiş (Planlandı, Devam Ediyor) ya da tamamlanmış bir projeye açılabilir." |
| Ek geliştirmenin projesi değişti / türü çevrildi | `400` | "Ek geliştirmenin ait olduğu proje değiştirilemez." |
| Seçilen kişi uygun değil | `400` | "Seçilen kişinin «Analiz» yetkisi yok." |
| Bitiş tarihi talep tarihinden önce | `400` | `errors.dueDate`: "Bitiş tarihi talep tarihinden önce olamaz." |
| Proje kayıt almıyor (güncelleme) | `409` | "Proje bu durumda kayıt almıyor; kayıt eklenemez veya değiştirilemez." |
| Aynı anda kaydedildi / numara çakıştı | `409` | "Proje bu arada değiştirildi. Sayfayı yenileyin." |

## Bildirim noktaları

`INotificationService` üzerinden ([notifications-api.md](notifications-api.md)):

| Olay | Kime | Mesaj örneği |
| --- | --- | --- |
| Projenin sorumlusu oldu (yeni talep ya da değişiklik) | Sorumlu (işlemi yapan kendisi değilse) | "19 · Bayi Sipariş Portalı projesinin sorumlusu oldunuz." |

## Proje özeti (Faz 5 · F1)

Proje detayında "Genel Bilgiler" sekmesinin üstünde. Projenin kendi kayıtlarından o an hesaplanır; yeni tablo yok, hiçbir şey saklanmaz.
Plan: [phase-5-plan.md](phase-5-plan.md) → F1. Okuma: giriş yapmış her kullanıcı; proje yoksa 404.

```jsonc
// ProjectSummaryDto — GET /projects/{projectId}/summary
{
  "openIssues": {
    "open": 4, "inProgress": 2, "closed": 9,
    "overdue": 1,                 // kapanmamış ve termini geçmiş
    "closedLast30Days": 3,        // kapanma tarihi bugünden 30 gün öncesi ya da sonrası
    "byType": [ { "type": "Question", "count": 3 }, { "type": "Action", "count": 2 } /* … her tür, sıfırlar dahil */ ]
  },
  "risks": { "high": 1, "medium": 2, "low": 0, "closed": 1 },          // açık + izlenen riskler seviyesine göre
  "requirements": { "draft": 3, "inReview": 1, "approved": 5, "cancelled": 0 },
  "workItems": { "waiting": 3, "notStarted": 2, "started": 4, "completed": 5, "canceled": 1, "overdue": 1 }, // Faz 8
  "workload": [                                                          // kapanmamış açık konular, sorumluya göre
    { "userId": 1, "name": "Elif Yılmaz", "open": 3, "overdue": 1 },
    { "userId": null, "name": "Müşteri BT", "open": 2, "overdue": 0 }    // sistem dışı sorumlu
  ]
}
```

| # | Karar |
| --- | --- |
| F1-1 | Açık konular **durumuna ve türüne** göre gösterilir. Planda "önceliğine göre" yazıyor ama açık konuların öncelik alanı yok; tür dağılımı kullanıldı |
| F1-2 | Açık risk = `Open` ve `Monitoring`; seviye risk modülündeki kuralla (olasılık × etki: 1–7 düşük, 8–14 orta, 15–25 yüksek) |
| F1-3 | ~~Takip edilen doküman~~ Faz 8: doküman takibi kalktı; yerine görevler durum kategorisine göre ve gecikmiş olanlar (bitmemiş, termini geçmiş) |
| F1-4 | Ekip iş yükü: kapanmamış açık konular sorumluya göre; ekip üyesi kullanıcı kimliğiyle, sistem dışı kişi kayıttaki adıyla. En çok açık konusu olan önce, eşitse en çok gecikmesi olan, sonra ada göre. Gösterge panelinin iş yükü (F2) kişinin açık görevlerini de sayar |
| F1-5 | Ekranda her kutu ilgili sekmeyi açar (Açık Konular, Riskler, Gereksinimler, Görevler) |

Kod: `Isdlc.Application/Projects/` → `IProjectSummaryService`, `ProjectSummaryService`, `ProjectSummaryRules` (saf; her sayım veritabanısız test edilir).
Ekran: `features/projects/project-summary`.

## Kod yerleşimi

| Katman | Dosyalar |
| --- | --- |
| `Isdlc.Domain/Projects/` | `Project`, enum'lar (mevcut) |
| `Isdlc.Application/Projects/` | `IProjectService`, `ProjectService`, DTO'lar, `ProjectFilter`, Proje No üretimi |
| `Isdlc.Api/Controllers/` | `ProjectsController` (`/api/v1/projects`) |
| `Isdlc.Application/Identity/`, `Isdlc.Api/Controllers/` | `UserLookupDto`, `GET /users` (karar 5) |

## Ekranlar (frontend)

| Ekran | Yer | Not |
| --- | --- | --- |
| Proje listesi | `features/projects/project-list` | Filtreler, arama, sayfalama |
| Talep formu (yeni / düzenle) | `features/projects/project-form` | Talep Kayıt Formu'nun sırasıyla; doğrulama hataları alan altında. Yeni projede şirketin aktif şablonu varsa "Proje şablonu" seçimi |
| Proje detayı | `features/projects/project-detail` | Üstte özet, altta sekmeler. Ek geliştirmede ait olduğu proje üstte bağlantı olarak görünür |

**Proje detayı sekmeleri:** her sekme `projectId` alan ayrı bir bileşendir; sahibi kendi modülünü yazar.

| Sekme | Bileşen | Sahibi |
| --- | --- | --- |
| Genel Bilgiler | `Projects` | Dide |
| Görevler | `features/work-items/work-item-list` | Erva (Faz 8 · B4) |
| Zaman Çizelgesi | `features/audit/project-timeline` | Dide |
| Talep Analizi | `features/request-analysis` | Dide (Faz 4 · E3) |
| Ek Geliştirmeler (yalnızca yeni yazılım projesinde) | `features/projects/add-on-list` | Dide (D3) |
| Seviye & Uygunluk | `features/assessment` | Modül sahibi |
| Gereksinimler, Riskler | Faz 2–3 | Modül sahibi |
| Açık Konular, Toplantı Tutanakları | `features/open-issues`, `features/meetings` | Erva |
| Kayıt Geçmişi | `features/audit/audit-log` | Modül sahibi |

Faz 8'de **Süreç** ve **Dokümanlar** sekmeleri kalktı (karar 14, 15c).

## Yapay zekâ: e-postadan talep taslağı (Faz 5 · F6)

Yeni talep formunda **"E-postadan doldur"**: talebi açan kişi talebin geldiği e-postayı yapıştırır, yapay zekâ formu doldurur,
kişi kontrol edip normal şekilde kaydeder. Hiçbir şey kaydedilmez. Durum: **taslak.** Sorumlu: Erva.
Plan: [phase-5-plan.md](phase-5-plan.md) → F6. Ajan kuralları: [ai-vision.md](ai-vision.md) (yalnızca sahte veri).

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `POST /agents/request-draft` | E-postadan talep formu önerisi | `200` `RequestDraftDto` |

- **Yetki:** talebi açabilen kişi, yani **Analiz** yetkisi olan; diğerleri `403` (talep açmakla aynı mesaj).
- **Gönderilen:** yalnızca e-posta metni ve bugünün tarihi (göreli tarihler için). E-posta adresi, telefon, IBAN ve TCKN
  modele gitmeden gizlenir, cevaptaki yer tutucular backend'e dönmeden geri konur; iletişim bilgisi bu yüzden doğru gelir.
- Servis ayarlı değilse ya da cevap vermiyorsa `503` (tutanak asistanıyla aynı mesajlar). `GET /agents/status` cevabındaki
  `requestAssistantEnabled` düğmenin görünüp görünmeyeceğini söyler.

```jsonc
// İstek
{ "emailText": "Kimden: Ayşe Kaya <ayse.kaya@ornek.com>
Konu: Depo stok takip ekranı
..." }   // zorunlu, en fazla 20000

// RequestDraftDto (alanların hepsi boş olabilir; boş alan "e-postada yok" demektir)
{
  "name": "Depo stok takip ekranı",               // en fazla 200
  "description": "Depodaki ürünlerin anlık stok durumunun izlenmesi isteniyor...",  // en fazla 2000
  "customerName": "Örnek Lojistik A.Ş.",           // talep sahibi firma / birim, en fazla 200
  "requesterName": "Ayşe Kaya",                    // en fazla 200
  "requesterContact": "ayse.kaya@ornek.com",       // e-posta ya da telefon, en fazla 200
  "requestType": "NewProject",                     // RequestType; e-posta bir türü açıkça söylemiyorsa null
  "requestDate": "2026-11-18",                     // e-postanın tarihi; yoksa null (form bugünü bırakır)
  "dueDate": "2026-12-31",                         // istenen bitiş; yoksa null
  "notes": "Mobil cihazdan da erişim istendi.",     // açıklamaya girmeyen ek bilgi, en fazla 2000
  "warnings": ["Talep sahibi firma e-postada açıkça yazmıyor; imzadaki alan adından tahmin edildi."],
  "modelName": "gemini-2.5-flash"
}
```

| Kural | Açıklama |
| --- | --- |
| Uydurma yok | Model yalnızca e-postada geçen bilgiyi yazar; geçmeyen alan `null` |
| Sınırı aşan alan | Formun sınırını aşan metin ya da bilinmeyen tür `null` gelir; gerisi kullanılır |
| `dueDate` | `requestDate`'ten önceyse `null` ve uyarı |
| Kanal | Form kanalı **E-posta** yapar; taslakta yoktur |
| Formda kalan | Kaynak (iç / dış), şirkete özel alanlar, sorumlu: kişi seçer |
| Ek geliştirme | `AdditionalModule` önerilirse ait olduğu projeyi kişi seçer; model proje seçmez |

**Ekran:** yeni talep formunun üstünde katlanır bir "E-postadan doldur" kutusu (yalnızca yeni talepte ve servis açıkken).
"Yapay zekâ ile doldur" yalnızca kişinin henüz doldurmadığı alanları doldurur; uyarılar kutunun altında görünür.

## Açık konular

1. **Proje No nereden başlayacak?** Şirketin Proje Kayıt Listesi'nde (032) numara verilmiş projeler varsa uygulamanın
   numaraları onlarla çakışır. Şimdilik 1'den başlar; analistlerden mevcut son numara öğrenilirse başlangıç numarası
   ayar olarak eklenir.
2. ~~**Talep türü (`requestType`)**: hangi akışa girileceğini belirler.~~ Faz 8: akış yok; talep türü yalnızca bilgi ve ek
   geliştirmenin işaretidir (`AdditionalModule` + `parentProjectId`).
3. **Ek geliştirme numarası** (`14 / EG-01`): akış görselinde biçim yazmıyor; analistlere teyit ettirilecek (phase-4-plan.md → Açık konular 4).
4. **Öncelik (`priority`)**: Eskiden akış veriyordu; Faz 8'den beri değiştiren bir uç yok. Talep formuna mı eklenecek,
   kalkacak mı, ekip karar verecek.
