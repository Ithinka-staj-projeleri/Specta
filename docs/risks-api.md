# Risks Modülü — API Sözleşmesi

Projenin risk kayıtları (Risk Analiz Formu, akış 4.8): olasılık × etki skoru, önleyici aksiyon ve sorumlu.
Veri modeli: [data-model.md](data-model.md) → "Proje kayıtları" → `Risk`. Durum: **uygulandı** (#91 entity, #92 API, #93 ekran). Sorumlu: Baran.

Bütün uç noktalar AGENTS.md'deki ortak kurallara uyar: `/api/v1/` öneki, enum'lar metin, tarihler UTC / ISO 8601,
hatalar `ProblemDetails`, listeler `items` + `totalCount`, JSON alanları camelCase.
Risk, projenin alt kaynağıdır (`/api/v1/projects/{projectId}/risks`).

## Ortak kurallar

Proje kayıtlarının ortak kuralları ([data-model.md](data-model.md) → "Proje kayıtları") aynen geçerlidir:

- **Okuma:** giriş yapmış her kullanıcı.
- **Ekleme / değiştirme:** giriş yapmış her aktif kullanıcı, **yalnızca aktif projede** (değilse 409).
- **Silme yok.** Gerçekleşmeyecek ya da yanlış girilmiş risk `Closed` yapılır; gerekçe açıklamaya yazılır.
- Başka bir projeye ait bir riskin `Id`'si istenirse kayıt yokmuş gibi 404 döner.
- **Eş zamanlı düzenleme:** MVP'de son kaydeden kazanır (`RowVersion` yok). Her değişiklik denetim kaydında görünür.

## Skor ve seviye

| Kavram | Kural |
| --- | --- |
| `probability`, `impact` | 1–5 arası tam sayı |
| `score` | `probability × impact` (1–25). **Saklanmaz**, her okumada hesaplanır; böylece olasılık veya etki değişince eskimez |
| `severity` | Skordan türetilir: 1–7 `Low` (Düşük), 8–14 `Medium` (Orta), 15–25 `High` (Yüksek). Saklanmaz |

Eşikler prototipteki ısı haritasıyla aynıdır. Hesap tek yerde yazılır (`Risks/RiskRules.cs`) ve veritabanısız test edilir.

## Uç noktalar

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /projects/{projectId}/risks` | Projenin riskleri (filtreli, sayfalı) | `200` `PagedResult<RiskListItemDto>` |
| `GET /projects/{projectId}/risks/matrix` | Isı haritası: kapanmamış risklerin olasılık × etki hücrelerine dağılımı | `200` `RiskMatrixDto` |
| `GET /projects/{projectId}/risks/{riskId}` | Tek kayıt | `200` `RiskDto` |
| `POST /projects/{projectId}/risks` | Yeni risk | `201` `RiskDto` |
| `PUT /projects/{projectId}/risks/{riskId}` | Riski güncelle (durum dahil) | `200` `RiskDto` |

Prototipte olduğu gibi durum formun bir alanıdır; ayrı bir durum uç noktası yoktur.

**Liste filtreleri** (hepsi isteğe bağlı): `status` (`RiskStatus`), `categoryId` (şirketin kategorisi), `severity` (`RiskSeverity`),
`probability` ve `impact` (ikisi birlikte gönderilir → ısı haritasında tıklanan hücre), sayfalama `page`, `pageSize`.
**Sıralama:** kapanmamışlar önce; sonra skor (yüksek olan önce); sonra `Code`.

## DTO'lar

```jsonc
// RiskListItemDto
{
  "id": 7,
  "code": "RSK-001",
  "title": "ERP servis dokümantasyonu eksik",
  "categoryId": 3,                    // null: kategori seçilmedi
  "categoryName": "Teknik",
  "probability": 4,
  "impact": 4,
  "score": 16,
  "severity": "High",
  "mitigation": "Servis sahibiyle teknik çalıştay; POC ile doğrulama",
  "owner": { "id": 4, "fullName": "Can Öztürk" },
  "status": "Open"
}

// RiskDto = RiskListItemDto alanları +
{
  "projectId": 1,
  "description": "Servislerin girdi/çıktı tanımları güncel değil.",
  "createdBy": { "id": 1, "fullName": "Elif Yılmaz" },
  "createdAt": "2026-11-09T09:12:00Z",
  "updatedAt": null
}

// CreateRiskDto (POST)
{
  "title": "ERP servis dokümantasyonu eksik",
  "description": null,
  "categoryId": 3,
  "probability": 4,
  "impact": 4,
  "mitigation": "Servis sahibiyle teknik çalıştay; POC ile doğrulama",
  "ownerUserId": 4
}

// UpdateRiskDto (PUT) = CreateRiskDto alanları +
{ "status": "Monitoring" }

// RiskMatrixDto — yalnızca kapanmamış riskler sayılır; boş hücreler gönderilmez
{
  "cells": [
    { "probability": 4, "impact": 4, "count": 1 },
    { "probability": 3, "impact": 3, "count": 2 }
  ],
  "countBySeverity": { "low": 0, "medium": 2, "high": 1 }
}
```

| Alan | Kural | Hata mesajı |
| --- | --- | --- |
| `title` | Zorunlu, en fazla 300 karakter | "Risk tanımı zorunludur." |
| `description` | İsteğe bağlı, en fazla 2000 karakter | |
| `categoryId` | İsteğe bağlı. Yeni seçilen kategori şirketin aktif kategorisi olmalı; sonradan pasife alınan kategori riskte kalabilir | `errors.categoryId`: "Seçilen risk kategorisi bulunamadı ya da pasif." |
| `probability`, `impact` | Zorunlu, 1–5 | "Olasılık 1 ile 5 arasında olmalıdır.", "Etki 1 ile 5 arasında olmalıdır." |
| `mitigation` | İsteğe bağlı, en fazla 2000 karakter | |
| `ownerUserId` | Zorunlu; aktif bir kullanıcı olmalı | "Sorumlu seçilmelidir.", "Seçilen sorumlu aktif bir kullanıcı değil." |
| `status` | `PUT`'ta zorunlu. Yeni risk her zaman `Open` başlar | |

## Risk kategorileri

Kategoriler **şirketin kendi listesidir** (`RiskCategory`, Yönetim → Risk Kategorileri; `AddRiskCategories`). Gereksinim türleri
gibi: Şirket Yöneticisi ekler, adını değiştirir, pasife alır; silinmez. Riskte kategori isteğe bağlıdır; yeni şirketin kategorisi
yoktur. Eski sabit kategoriler (Risk Analiz Formu'ndan: Teknik, Kapsam, Paydaş, Takvim, Maliyet, Veri, Güvenlik / Gizlilik,
Tedarikçi) onları kullanan şirketlere bu adlarla taşındı.

| Uç nokta | Açıklama | Cevap |
| --- | --- | --- |
| `GET /risk-categories?activeOnly=true` | Şirketin kategorileri, ada göre; `activeOnly` pasifleri çıkarır | `200` `RiskCategoryDto[]` (`id`, `name`, `isActive`) |
| `POST /risk-categories` | Yeni kategori (`{ "name": "Teknik" }`, en fazla 50 karakter) | `201`; `403` Şirket Yöneticisi değil; `409` ad şirkette var |
| `PUT /risk-categories/{id}` | Ad ve aktiflik (`{ "name": "...", "isActive": false }`) | `200`; `403`, `404`, `409` |

## Hata durumları

| Durum | Kod | Örnek `detail` |
| --- | --- | --- |
| Proje veya risk bulunamadı | `404` | "Risk bulunamadı." |
| Alanlar geçersiz | `400` | "Risk tanımı zorunludur." |
| Sorumlu kullanıcı yok veya pasif | `400` | "Seçilen sorumlu aktif bir kullanıcı değil." |
| Isı haritası filtresinde yalnızca biri gönderildi | `400` | "Olasılık ve etki birlikte gönderilmelidir." |
| Proje aktif değil | `409` | "Proje aktif değil; kayıt eklenemez veya değiştirilemez." |
| Aynı anda aynı kod verildi | `409` | "Kayıt numarası çakıştı. Lütfen tekrar deneyin." |

## Bildirim noktaları

`INotificationService` üzerinden ([notifications-api.md](notifications-api.md)):

| Olay | Kime | Mesaj örneği |
| --- | --- | --- |
| Riskin sorumlusu bir kullanıcı oldu (yeni kayıt veya sorumlu değişti) | O kullanıcı (işlemi yapan kendisi değilse) | "ISDLC-2026-014 · RSK-003 size atandı: ERP servis dokümantasyonu eksik" |
| Risk yüksek seviyeye çıktı (yeni kayıtta ya da güncellemede skor 15 ve üstü oldu) | Projenin sorumlusu (varsa ve işlemi yapan kendisi değilse) | "ISDLC-2026-014 · RSK-003 yüksek risk (skor 20)" |

## Kod yerleşimi

| Katman | Dosyalar |
| --- | --- |
| `Isdlc.Domain/Risks/` | `Risk`, `RiskCategory` (şirketin kategorisi), `RiskStatus`, `RiskSeverity` |
| `Isdlc.Application/Risks/` | `IRiskService`, `RiskService`, DTO'lar, `RiskRules` (skor, seviye; saf kurallar) |
| `Isdlc.Infrastructure/Risks/` | `RiskConfiguration` |
| `Isdlc.Api/Controllers/` | `RisksController` (yollar tam yazılır: `/api/v1/projects/{projectId:int}/risks`) |

Kod numarası `Common/RecordCodes.cs` ile verilir (`OpenIssues` ve `Meetings` ile aynı). Sorumlu doğrulaması
açık konulardaki aktif kullanıcı kontrolünün aynısıdır.

## Ekranlar (frontend)

| Ekran | Yer |
| --- | --- |
| Riskler (proje detayı sekmesi): ısı haritası, liste, filtreler, ekle/düzenle | `features/risks` |

Bileşen, `Projects` modülünün (Dide) proje detay sayfasına `projectId` alan bir sekme olarak eklenir; kapanmış projede salt okunurdur.
Menüdeki genel "Risk Yönetimi" sayfası (bütün projelerin riskleri) MVP'de yoktur; gerekirse `Dashboard` ile birlikte ele alınır.

## Yapay zekâ önerileri (`Agents`)

Riskler sekmesindeki "Yapay zekâ ile risk öner" ve risk formundaki "Yapay zekâ ile puan ve aksiyon öner" butonları için.
**Hiçbir şey kaydedilmez:** öneri risk formunu doldurur, kişi kontrol edip yukarıdaki `POST /risks` ile kaydeder.
Butonlar `GET /agents/status` → `riskAssistantEnabled` doğruysa ve proje aktifse görünür. Tasarım: [ai-vision.md](ai-vision.md).

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `POST /projects/{projectId}/risks/suggestions` | Metinden riskler: bul, puanla, önleyici aksiyon öner | `200` `RiskSuggestionsDto` |
| `POST /projects/{projectId}/risks/assessment-suggestion` | Formda yazılan risk için olasılık, etki ve önleyici aksiyon | `200` `RiskAssessmentSuggestionDto` |

```jsonc
// SuggestRisksDto (POST .../risks/suggestions)
{ "sourceText": "ERP entegrasyonu için test ortamı henüz yok. Müşteri BT erişimi gelecek cuma gönderecek." }

// RiskSuggestionsDto
{
  "items": [
    {
      "title": "ERP test ortamı geç gelirse entegrasyon testleri gecikir.",
      "description": null,
      "categoryId": 3, "categoryName": "Teknik", // null: model kategori vermedi, kişi seçer
      "probability": 4, "impact": 4,     // null: model puanlamadı (warnings nedenini söyler)
      "score": 16, "severity": "High",   // RiskRules ile hesaplanır
      "assessmentReason": "Erişim tarihi belli ama test ortamı henüz kurulmamış.",
      "mitigation": "Müşteri BT'den yazılı termin alınır; gecikmeye karşı sahte servisle test edilir.",
      "evidence": "ERP entegrasyonu için test ortamı henüz yok.",
      "warnings": []
    }
  ],
  "skippedCount": 0,                     // doğrulamadan geçemeyen öneriler; yalnızca sayılır
  "modelName": "gemini-..."
}

// SuggestRiskAssessmentDto (POST .../risks/assessment-suggestion)
{ "title": "Lisans teslimi gecikebilir", "description": null }

// RiskAssessmentSuggestionDto
{ "probability": 3, "impact": 4, "score": 12, "severity": "Medium",
  "assessmentReason": "…", "mitigation": "…", "warnings": [], "modelName": "gemini-..." }
```

| Alan | Kural |
| --- | --- |
| `sourceText` | Zorunlu, en fazla 20000 karakter. E-posta, telefon, IBAN ve TCKN modele gitmeden gizlenir; **yalnızca sahte veri** |
| `title`, `description` (puan önerisi) | Formdaki kurallar: zorunlu / 300, isteğe bağlı / 2000 |
| `probability`, `impact` | İkisi de 1–5 ise gönderilir; biri eksik ya da aralık dışındaysa ikisi de `null` olur ve uyarı eklenir |
| `categoryId`, `categoryName` | Servise şirketin aktif kategorilerinin adları gönderilir; model bunlardan birini seçer (büyük/küçük harf fark etmez). Listede olmayan ad ya da hiç kategori yoksa `null` |
| `title` (öneri) | Boş ya da 300 karakterden uzun öneri atlanır ve `skippedCount`'a eklenir |
| `warnings` | Ajanın uyarıları: dayanak metinde bulunamadı, model puanlamadı, geçersiz kategori / puan |

Formda: öneri riskin alanlarını doldurur (sorumlu, işlemi yapan kişi olarak gelir). Puan önerisi olasılık ve etkiyi
değiştirir; önleyici aksiyon alanı boşsa doldurur, doluysa öneriyi yanında "Bunu kullan" ile gösterir.

Hatalar: proje yok `404`, proje aktif değil `409`, servis ayarlı değil, çalışmıyor ya da model hata verdi `503`
(Türkçe `detail`). Backend, `ai/` servisinin `POST /v1/risk/suggestions` ve `POST /v1/risk/assessment` uç noktalarını
`Isdlc.Infrastructure/Agents/HttpAgentClient.cs` ile çağırır; ajanın prompt'ları `ai/isdlc_ai/prompts/risk/`.

## Ekip onayı bekleyen kararlar

1. **Kod biçimi `RSK-001`:** prototipte `RSK-01`; diğer proje kayıtlarıyla (`AK-001`, `TT-001`) aynı olsun diye 3 hane.
2. **Skor ve seviye saklanmaz,** her okumada hesaplanır.
3. **Sorumlu yalnızca ekip üyesidir** (`ownerUserId` zorunlu). Açık konulardaki gibi sistem dışı sorumlu (`ownerName`) yoktur;
   müşteri tarafındaki bir işi takip etmek gerekirse açık konu açılır.
4. **"Talep Sahibi ile paylaşılır"** işareti Ithinka'nın formundan geliyordu; talep sahibi alanı kalktığı için migration
   `RemoveFormSpecificFields` ile kaldırıldı.
5. **Durumlar:** `Open` (Açık), `Monitoring` (İzleniyor), `Closed` (Kapandı). Kapanmış risk yeniden açılabilir.
