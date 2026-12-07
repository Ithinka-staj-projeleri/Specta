# Dashboard Modülü — API Sözleşmesi

Gösterge paneli: giriş yapan kullanıcıya bekleyen işlerini ve projelerin genel durumunu gösteren ana sayfa.
Yeni tablo yoktur; mevcut kayıtlardan (`Project`, `StepRecord`, `OpenIssue`) hesaplanır.
Durum: **onaylandı** (10 Kasım 2026); API ve ekran uygulandı. Risk ve seviye göstergeleri **onaylandı**
(aşağıda "Ek: risk ve seviye göstergeleri"). Faz 5 · F2 eklemeleri (aşağıda "Faz 5: bu hafta ve ekip iş yükü") uygulandı. Sorumlu: Dide.

Uç nokta AGENTS.md'deki ortak kurallara uyar: `/api/v1/` öneki, enum'lar metin, tarihler UTC / ISO 8601
(`DateOnly` alanları `2026-11-10` biçiminde), hatalar `ProblemDetails`, JSON alanları camelCase.

## Önerilen kararlar

| # | Soru | Öneri |
| --- | --- | --- |
| 1 | Panel herkese aynı mı? | Genel bölümler herkese aynı; **"Bana bekleyenler"** bölümleri giriş yapan kullanıcıya göre hesaplanır |
| 2 | "Bana bekleyen adım" ne demek? | Projenin mevcut adımını kullanıcı yapabiliyorsa: Process'teki yetki kuralının aynısı (`ApproverPermission ?? ResponsiblePermission` kullanıcının yetkilerinde var mı, `ProcessProgress.CanActOnStep`; Faz 7 · A2). Panelde görünen her iş, kullanıcının gerçekten yapabileceği bir iştir |
| 3 | İş Analisti bütün analistlerin işlerini mi görür? | Hayır. Adım «Analiz adımları» yetkisi istiyorsa yalnızca kişinin **analisti olduğu** projeler, «Proje yönetimi adımları» istiyorsa yalnızca **yöneticisi olduğu** projeler listelenir. Projeye o görevde kimse atanmamışsa adım o yetkisi olan herkese görünür. Diğer yetkiler (Onay ve karar, Teklif ve anlaşma, Geliştirme, Test) o yetkinin bütün işlerini görür (Faz 7 · A2) |
| 4 | "Tüm projeler" / "Benim projelerim" | Varsayılan `all`: şirketteki bütün talep ve projeler; şirketteki herkes hepsini görür. `?scope=mine` (Faz 8'de genişledi): genel bölümler yalnızca kullanıcının çalıştığı projelerden hesaplanır (`ProjectPeople.WorksOn`; projeler listesindeki "Tüm kişiler" filtresiyle aynı): **sorumlusu** olduğu, **görev atandığı** ya da **açık konunun sorumlusu olduğu** projeler (görev bitmiş, konu kapanmış olsa da). Böylece yetkisi olmayan biri de (ör. tek görevi olan pazarlamacı) kendi projelerini görür |
| 5 | Kapanış tarihi nereden gelir? | `Project`'te kapanış tarihi alanı yoktur. Kapanmış kaydın **son süreç kaydının** (`StepRecord.PerformedAt`) tarihi kullanılır. Yeni kolon gerekmez |
| 6 | "Ne kadar süredir bekliyor" nasıl hesaplanır? | Son süreç kaydından bu yana geçen gün; hiç kaydı yoksa talebin açıldığı tarihten (`CreatedAt`) |
| 7 | Liste uzunlukları | Her liste en fazla 10 satır ve toplam sayı döner (`totalCount`). Tamamı için ilgili sayfaya bağlantı verilir. Bu yüzden panel sayfalanmaz |
| 8 | Grafik kütüphanesi | **Eklenmez.** Aşama dağılımı ve ilerleme çubukları CSS ile çizilir (yığına yeni paket eklememek için) |
| 9 | Risk, seviye ve denetim göstergeleri | Modüller gelince eklenir. Risk ve seviye: "Ek: risk ve seviye göstergeleri"; diğerleri: "Sonra eklenecekler" |

## Uç nokta

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /dashboard` | Panelin bütün verisi tek istekte | `200` `DashboardDto` |
| `GET /dashboard?scope=mine` | Genel bölümler yalnızca kullanıcının projelerinden | `200` `DashboardDto` |

- **Okuma:** giriş yapmış her kullanıcı. Panel yalnızca okur; hiçbir şey değiştirmez.
- `scope` yalnızca **genel** bölümleri etkiler; "Bana bekleyenler" bölümleri zaten kişiseldir.
- "Bugün" UTC tarihidir (açık konulardaki gecikme hesabıyla aynı).

## DTO

```jsonc
// DashboardDto
{
  "scope": "All",                       // "All" | "Mine"

  // ---- Özet kartları ----
  "summary": {
    "waitingRequests": 6,               // onay bekleyen talepler: aktif, aşama 1–3 (Projects phase=Request)
    "activeProjects": 4,                // aktif, aşama 4–13 (Projects phase=Project&status=Active)
    "myWaitingSteps": 3,                // bana bekleyen adımların toplamı (karar 2, 3)
    "overdueOpenIssues": 5,             // aktif projelerde geciken açık konular
    "overdueProjects": 1,               // aktif ve bitiş tarihi (DueDate) geçmiş projeler
    "finishedThisYear": {               // bu yıl sonuçlanan kayıtlar (karar 5)
      "closed": 2, "lost": 1, "rejected": 1, "redirected": 0
    }
  },

  // ---- Aşamalara göre aktif kayıtlar (13 satır, boş aşamalar dahil) ----
  "stages": [
    { "stageOrder": 1, "shortTitle": "Talep Kaydı", "count": 2 },
    { "stageOrder": 2, "shortTitle": "Talep Anlama & Seviye", "count": 1 }
    // ... 13'e kadar
  ],

  // ---- Bana bekleyen adımlar (en uzun bekleyen önce) ----
  "myWaitingSteps": {
    "totalCount": 3,
    "items": [
      {
        "project": { "id": 3, "code": "ISDLC-2026-016", "name": "B2B Sipariş Portalı v2" },
        "step": { "id": 31, "code": "4.5", "stageOrder": 4, "stageShortTitle": "Ön Analiz & Plan" },
        "isApproval": true,               // adımın ApproverPermission'ı var
        "isDecision": true,
        "waitingSince": "2026-11-03T09:00:00Z",
        "waitingDays": 7
      }
    ]
  },

  // ---- Bana atanan açık konular (kapanmamış; geciken önce, sonra termin, sonra kod) ----
  "myOpenIssues": {
    "totalCount": 2,
    "items": [
      {
        "project": { "id": 1, "code": "ISDLC-2026-014", "name": "Saha Servis Mobil Uygulaması" },
        "id": 12, "code": "AK-003", "type": "Action", "title": "İş emri ekran taslakları",
        "owner": { "userId": 4, "name": "Can Öztürk" },
        "dueDate": "2026-11-12", "status": "Open", "isOverdue": false
      }
    ]
  },

  // ---- Geciken açık konular (aktif projeler; en eski termin önce) ----
  "overdueOpenIssues": {
    "totalCount": 5,
    "items": [ /* myOpenIssues ile aynı satır */ ]
  },

  // ---- Son hareketler (son 10 süreç kaydı, en yeni önce) ----
  "recentActivity": [
    {
      "project": { "id": 2, "code": "ISDLC-2026-015", "name": "İK İzin Yönetim Modülü" },
      "stepCode": "7.4",
      "action": "Completed",              // StepAction
      "performedBy": { "id": 1, "fullName": "Elif Yılmaz" },
      "performedAt": "2026-11-09T14:20:00Z"
    }
  ]
}
```

| Alan | Kural |
| --- | --- |
| `summary.waitingRequests`, `summary.activeProjects` | Projects'teki `phase` tanımının aynısı; panel ile listeler aynı sayıyı gösterir |
| `summary.overdueOpenIssues`, `overdueOpenIssues` | `Status != Closed` ve `DueDate` bugünden önce; yalnızca aktif projeler (kapanmış projenin açık konusu panelde gecikme sayılmaz) |
| `summary.overdueProjects` | `Status = Active` ve `DueDate` bugünden önce |
| `summary.finishedThisYear` | Durumu `Active` olmayan ve son süreç kaydı bu yıl (UTC) olan kayıtlar, duruma göre |
| `stages` | Yalnızca aktif kayıtlar, mevcut adımın aşamasına göre; 13 aşamanın hepsi döner (sayısı 0 olanlar dahil) |
| `myWaitingSteps` | Karar 2 ve 3. Sıralama: `waitingSince` en eski önce |
| `myOpenIssues` | `OwnerUserId` = kullanıcı, `Status != Closed`, yalnızca aktif projeler |
| `recentActivity` | `StepRecord`'lar; `scope=mine` iken yalnızca kullanıcının projelerinden |

## Ekran

Menüdeki **Gösterge Paneli** (`/dashboard`, girişten sonra açılan ilk sayfa). Yukarıdan aşağıya:

1. **Başlık:** "Merhaba, Elif" ve sağda "Tüm projeler / Yalnızca benim projelerim" seçimi (`scope`; seçim adres çubuğunda tutulur).
2. **Özet kartları:** Onay bekleyen talepler · Aktif projeler · Bana bekleyen adımlar · Geciken açık konular ·
   Takvimi geçen projeler · Bu yıl kapanan projeler (kapandı / kaybedildi / reddedildi / yönlendirildi).
   Her kart ilgili listeye gider (ör. "Onay bekleyen talepler" → `/requests`).
3. **İki sütun:**
   - Sol: **Bana bekleyen adımlar** (proje, adım, "onay" rozeti, kaç gündür bekliyor) → satır projenin Süreç sekmesini açar.
   - Sağ: **Bana atanan açık konular** → satır projenin Açık Konular sekmesini açar.
4. **Aşamalara göre aktif kayıtlar:** 13 aşamalık yatay çubuklar (aşama 1–3 talep, 4–13 proje rengiyle).
5. **Geciken açık konular** ve **Son hareketler** (iki sütun).

Liste boşsa kısa bir mesaj gösterilir ("Bekleyen adımınız yok."). Mobilde sütunlar alt alta gelir.

## Ek: risk ve seviye göstergeleri

Risks (#91–#93) ve Assessment (#96–#98) gelince eklenen göstergeler. Durum: **onaylandı** (#104).
Mevcut alanlar değişmez; `DashboardDto`'ya yeni alanlar eklenir (ekran ve testler bozulmaz).

### Kararlar

| # | Soru | Öneri |
| --- | --- | --- |
| 10 | "Yüksek risk" nedir? | Kapanmamış (`Open`, `Monitoring`) ve seviyesi **Yüksek** olan risk: skor (olasılık × etki) 15 ve üstü. Eşik ve hesap Risks'teki `RiskRules`'tan alınır, panelde ayrıca yazılmaz; böylece Riskler sekmesiyle hep aynı sonucu verir |
| 11 | Hangi projelerin riskleri sayılır? | Yalnızca **aktif** projeler (kapanmış projenin riski panelde uyarı vermez); `scope=mine` iken kullanıcının projeleri |
| 12 | Seviye dağılımı neyi sayar? | Aktif kayıtları (talep + proje) `Project.Level`'e göre: Seviye 1 / 2 / 3 / **Belirlenmedi**. "Belirlenmedi" sayısı 2.4'te seviyesi uygulanmamış işleri gösterir |
| 13 | "Uygunluk kararı bekleyen talepler" nedir? | Faz 4 · B2: mevcut adımı **4** (müşteri uygunluğu; yalnızca dış talepler bu adıma gelir) olan aktif talepler. Her satırda müşteri uygunluk anketinin puanı ve sonucu ya da "Anket eksik" yazar. Sonuç `CustomerFitRules` ve formun eşiklerinden hesaplanır, sekmeyle aynıdır. İş analisti 4. adımdaki kararı buradan görür. (Faz 1'deki 6 ölçütlü kabul puanlaması kalktı.) |
| 14 | Kişiye özel mi? | Hayır; ikisi de genel bölümdür ve `scope`'a uyar. Kişiye özel karşılıkları zaten "Bana bekleyen adımlar"dadır (3.1 analistin, 3.2 yöneticinin listesinde) |

### DTO'ya eklenenler

```jsonc
// DashboardDto'ya eklenen alanlar
{
  "summary": {
    // ... mevcut alanlar
    "highRisks": 3                      // aktif projelerde kapanmamış yüksek riskler (karar 10, 11)
  },

  // ---- Yüksek riskler (en yüksek skor önce, sonra proje kodu, sonra risk kodu) ----
  "highRisks": {
    "totalCount": 3,
    "items": [
      {
        "project": { "id": 1, "code": "ISDLC-2026-014", "name": "Saha Servis Mobil Uygulaması" },
        "id": 5, "code": "RSK-002", "title": "ERP entegrasyonu gecikebilir",
        "probability": 4, "impact": 5, "score": 20,
        "status": "Open",                 // RiskStatus
        "owner": { "id": 3, "fullName": "Ayşe Demir" }
      }
    ]
  },

  // ---- Seviyeye göre aktif kayıtlar (karar 12) ----
  "levels": { "level1": 2, "level2": 3, "level3": 1, "notSet": 4 },

  // ---- Kabul kararı bekleyen talepler (karar 13; en uzun bekleyen önce) ----
  "acceptanceQueue": {
    "totalCount": 2,
    "items": [
      {
        "project": { "id": 7, "code": "ISDLC-2026-021", "name": "Saha Ekibi Stok Takibi" },
        "stepCode": "4",
        "score": 78,                      // müşteri uygunluk anketinin puanı (0–100)
        "rating": "ConditionallyFit",     // CustomerFitRating; anket eksikse null
        "answeredCount": 10,              // cevaplanan soru sayısı
        "questionCount": 10,              // anketin soru sayısı
        "waitingSince": "2026-11-08T09:00:00Z"
      }
    ]
  }
}
```

| Alan | Kural |
| --- | --- |
| `summary.highRisks`, `highRisks` | Karar 10 ve 11. Liste en fazla 10 satır |
| `levels` | Karar 12. Toplamı, aktif kayıtların toplamına (`waitingRequests + activeProjects`) eşittir |
| `acceptanceQueue` | Karar 13. `waitingSince`: "Bana bekleyen adımlar"daki ile aynı (son süreç kaydı, yoksa talebin açılışı). En fazla 10 satır |

### Ekrana eklenenler

- **Özet kartları:** yedinci kart **"Yüksek riskler"**; sayı 0'dan büyükse kırmızı kenarlı.
- **Yeni iki sütun** (aşama çubuklarının altında):
  - Sol: **Yüksek riskler**: proje, risk kodu ve tanımı, skor rozeti (ör. "20 · Yüksek"), sorumlu → satır projenin **Riskler** sekmesini açar.
  - Sağ: **Uygunluk kararı bekleyen talepler** (Faz 4 · B2): proje, adım (4), puan ve sonuç rozeti (Uygun · Şartlı uygun · Riskli · Uygun değil)
    ya da "Anket eksik (6/10)" → satır projenin **Seviye & Uygunluk** sekmesini açar.
- **Seviye dağılımı:** aşama çubuklarının yanında küçük bir özet: "Seviye 1: 2 · Seviye 2: 3 · Seviye 3: 1 · Belirlenmedi: 4".

### Testler

Yüksek risk eşiği (14 sayılmaz, 15 sayılır), kapanmış risk ve kapanmış proje sayılmaz, `scope=mine`, seviye dağılımının
toplamı, kabul kuyruğunda yalnızca 3.1 / 3.2, eksik puanlamada öneri boş, tam puanlamada öneri `AssessmentRules` ile aynı.

## Faz 5: bu hafta ve ekip iş yükü (F2)

Plan: [phase-5-plan.md](phase-5-plan.md) → F2. Yeni tablo yok; `DashboardDto`'ya iki alan eklenir.

```jsonc
{
  // … mevcut alanlar …
  "myOpenIssuesDueThisWeek": { "totalCount": 2, "items": [ /* DashboardOpenIssueDto, "myOpenIssues" ile aynı */ ] },
  "teamWorkload": [
    { "user": { "id": 5, "fullName": "Can Öztürk" }, "permissions": ["Development"],
      "openIssues": 2, "overdueOpenIssues": 1, "waitingSteps": 1 }
  ]
}
```

| # | Karar |
| --- | --- |
| F2-1 | **Bu hafta bitirmeniz gereken açık konular** (ilk adı "Termini bu hafta dolan açık konularım"): giriş yapan kullanıcıya atanmış, kapanmamış, aktif projedeki ve termini **bugünden bu Pazar'a kadar** olan açık konular (hafta Pazartesi–Pazar). Gecikmişler burada değil, "Geciken açık konular"dadır. Sıralama ve en fazla 10 satır kuralı diğer listelerle aynı |
| F2-2 | **Ekip iş yükü:** bütün **aktif** kullanıcılar, işi olmasa da; kapanmamış açık konuları (sistem kullanıcısı olarak sorumlu oldukları), bunların gecikenleri ve bekleyen adımları. Yalnızca **aktif** kayıtlar sayılır (kapanan ya da ertelenen kayıt kimseyi beklemez); bütün akışlar dahil |
| F2-3 | **Bekleyen adım** "Bana bekleyen adımlar" ile aynı kuraldır: onaylayan rol, onaylayan yoksa sorumlu rol; iş analisti ve proje yöneticisi yalnızca atandıkları ya da kimsenin atanmadığı kayıtlarda. Bu yüzden kimsenin atanmadığı bir analist adımı her analistin sayısına girer |
| F2-4 | Ekip iş yükü **kapsamdan bağımsızdır** (`scope=mine` de bütün ekibi gösterir): bir kişinin yükü, panelde kimin projelerinin gösterildiğine göre değişmez |
| F2-5 | Sıralama: en yoğun önce (açık konu + bekleyen adım), eşitse en çok gecikmesi olan, sonra ada göre (Türkçe sıra) |
| F2-6 | Hesap ortak servistedir: `ITeamWorkloadService` (`Isdlc.Application/Dashboard/`). Kişi profili ve sorumlu önerisi (F9) aynı sayıları buradan alır; kurallar `TeamWorkloadRules`'ta, veritabanısız test edilir |

Proje özetindeki (F1) "Ekip iş yükü" yalnızca o projenin açık konularını sayar; bekleyen adımları saymaz.

## Sonra eklenecekler

| Gösterge | Bekleyen | Sorumlu |
| --- | --- | --- |
| Okunmamış bildirimler | `Notifications` API'si | Baran |
| Son değişiklikler (alan bazında) | — (Audit hazır; Son hareketler ile çakışmaması için ayrıca konuşulacak) | Dide |
| Gereksinim ve doküman ilerlemesi (proje bazında) | — (veri hazır; ilk sürümü kalabalıklaştırmamak için sonraya) | Dide |

## Uygulama sırası (her biri ayrı PR)

1. Bu doküman (ekip onayı) ✅
2. `DashboardService` ve `GET /dashboard`; testler (bekleyen adım kuralı, kapsam filtresi, sayılar, sıralama) ✅
3. Gösterge paneli ekranı ✅
4. Ek: risk ve seviye göstergeleri — bu bölüm (ekip onayı) ✅
5. Ek göstergelerin API'si ve testleri
6. Ek göstergelerin ekranı
