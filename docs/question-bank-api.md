# Soru Bankası (Faz 4 · B1) — API Sözleşmesi

Şirketin formları aynı yapıdadır: bir **iş tipi** ve **alt kategori** seçilir, o seçime ait soru listesi çıkar, her soru
projede cevaplanır, formun sonucu cevaplardan hesaplanır. Bu doküman o ortak yapıyı (soru setleri, sorular, seçenekler,
cevaplar) ve uç noktalarını anlatır. Durum: sözleşme **onaylandı** (#117); entity'ler, migration ve seed (2. adım), servisler ve API (3. adım) ile ortak ekran bileşeni (4. adım) uygulandı. Sorumlu: Baran. Faz 8 · B6 (soru seti düzenleme) aşağıda; uygulandı.
Plan: [phase-4-plan.md](phase-4-plan.md) → B1. Veri modeli: [data-model.md](data-model.md) → "Soru bankası".

> **Seviye ve uygunluk kaldırıldı.** Seviye Belirleme (`level`) ve Müşteri Uygunluk Anketi (`customer-fit`) Ithinka'nın kendi
> formlarıydı; `Assessment` modülüyle birlikte kalktılar (migration `RemoveAssessment`). Yalnızca onların kullandığı **soruya özgü,
> puanlı seçenekler** (`AnswerMode.QuestionOptions`, `QuestionOption.Points`, `QuestionOption.QuestionId`) ve formlara özgü sonuç alanı
> (`QuestionnaireDto.result`) de kalktı. Bugün üç set vardır; hepsinin seçenekleri setin ortak seçenekleridir. Aşağıda eski hâli anlatan
> yerler tarih olarak bırakılmadı, güncellendi.

Bütün uç noktalar AGENTS.md'deki ortak kurallara uyar: `/api/v1/` öneki, enum'lar metin, tarihler UTC / ISO 8601,
hatalar `ProblemDetails`, JSON alanları camelCase, doğrulama hataları `errors.<alanAdı>` altında Türkçe.

## Kim kullanır

| Soru seti | Kaynak form | İşi kim yapar | Ekranı |
| --- | --- | --- | --- |
| `request-analysis` | Talep Anlama Soru Listesi (002) v2 | Dide (E3) | Talep Analizi sekmesi |
| `risk-analysis` | Risk Analiz Formu (014) v2.0 | Baran (B4) | Riskler sekmesi |
| `internal-approval` | Gereksinimler İç Onay Kontrol Listesi (012) v2.0 | Dide (D7) | Gereksinimler → İç onay |

Bu PR yalnızca **ortak yapıyı** kurar: tablolar, seed biçimi, soruları listeleme ve cevap kaydetme, ortak özet.
Her formun kendine özgü sonucu (uygunluk oranı, risk derecesi) ve ekranı, yukarıdaki işlerin kendi PR'larında yapılır;
sözleşmenin "Formlara özgü sonuçlar" bölümü onların tasarlayabilmesi için şimdiden yazıldı.

## Formlardan çıkan ortak yapı

Üç formun "Sorular" ve "Parametreler" sayfaları incelendi (`Arşiv` klasörü kullanılmadı):

| | Talep Analizi | Risk Analizi | İç Onay |
| --- | --- | --- | --- |
| Soru sayısı (iç / dış / ilişkili) | 63 / 69 / 63 | 45 / 46 / 45 | 39 / 39 / 39 |
| Zorunlu / duruma bağlı | var (ör. dış: 38 / 31) | var (ör. dış: 31 / 15) | yok |
| Bölüm | Soru seviyesi: 1-Temel, 2-Kapsam, 3-Değerlendirme | — | — |
| Grup | Soru grubu ("İş İhtiyacı ve Problem") | Risk grubu + konu | Kontrol grubu |
| Seçenekler | Formun **ortak** dört durumu | Formun ortak dört değerlendirmesi | Formun ortak dört durumu |
| Soruya eşlik eden metin | Beklenen bilgi / çıktı, kaynak | Olası risk tanımı, öngörülen aksiyon, kaynak | Kaynak |
| Cevapta tutulan | Yanıt metni, açık konu / eksik bilgi, durum | Değerlendirme, risk nedeni, olasılık (1–3), şiddet (1–3) | Durum, açıklama |

Ortak iskelet: **soru seti → alt kategori → bölüm → grup → soru → seçenek**; cevap ise **proje → doldurulan form → soru başına cevap.**

- **İş tipi (Faz 8 · B6-6 ile kalktı):** sorular eskiden akışa göre (`new-software-project`) seçiliyordu; bütün sorular o tipteydi.
  Artık formlar yalnızca **talep projelerinde** (ek geliştirmeler dahil) listelenir (`QuestionnaireRules.HasForms`); süreç
  iyileştirme kaydında liste boş döner ve cevap kaydedilemez (404).
- **Alt kategori:** projenin talep kaynağıdır (`RequestSource`: `Internal` kurum içi, `External` dış / müşteri, `Affiliated` ilişkili şirket;
  `Affiliated` D1 ile eklenir). Formlardaki "TÜM ALT KATEGORİLER" satırları `null` alt kategoriyle tutulur ve her alt kategoride listelenir.

## Kavramlar

| Kavram | Kodda | Ne tutar |
| --- | --- | --- |
| Soru seti | `QuestionSet` | Form: kod (`risk-analysis`), ad, kaynak doküman kodu ve sürümü, eşikler |
| Soru | `Question` | Hangi iş tipi ve alt kategoride çıktığı, numara, sıra, bölüm, grup, konu, metin, zorunluluk, yardımcı metinler |
| Seçenek | `QuestionOption` | Bütün sete ait ortak seçenek: kod, etiket, anlamı |
| Doldurulan form | `Questionnaire` | Bir projede bir soru setinin doldurulması: iş tipi, alt kategori, katılanlar, tarih, onaylayan |
| Cevap | `QuestionAnswer` | Bir sorunun cevabı: seçenek, metin, not, olasılık, şiddet |

**Seçeneğin anlamı** (`OptionMeaning`): hesap ve ekran seçeneğin etiketine değil anlamına bakar; etiketler formdan aynen alınır.

| Anlam | Talep Analizi | Risk Analizi | İç Onay |
| --- | --- | --- | --- |
| `Complete` | Yanıtlandı | Risk Yok | Uygun |
| `Partial` | Kısmen Yanıtlandı | — | Kısmen Uygun |
| `Open` | Açık Konu Var | Belirsiz (Bilgi Eksik) | — |
| `Negative` | — | Risk Var | Uygun Değil |
| `NotApplicable` | Uygulanabilir Değil | Uygulanabilir Değil | Uygulanamaz |

Risk Analizi'nde "Risk Var" ve "Belirsiz" **puanlanır** (`isScored`): bu cevaplarda olasılık ve şiddet girilir, satır risk kaydına aktarılabilir (B4).

## Ortak kurallar

- **Soru bankası ana veridir:** denetim kaydına yazılmaz. Ithinka'nınki seed'den yüklenir (aşağıda "Seed"); Faz 8 · B6'dan sonra şirket yöneticisi de düzenler (aşağıda "Faz 8 · B6").
- **Doldurulan form ve cevaplar proje verisidir:** `IAudited` + `IProjectRecord`; her değişiklik projenin Kayıt Geçmişi'nde görünür.
- **Okuma:** giriş yapmış her kullanıcı. **Yazma:** giriş yapmış her aktif kullanıcı, **yalnızca aktif projede** (değilse 409). Proje kayıtlarıyla aynı.
- Bir projede her soru setinden **bir** doldurulan form vardır; ilk cevap kaydedilince oluşur. Silinmez; cevaplar değiştirilebilir ya da boşaltılabilir.
- **Alt kategori** form ilk oluşurken projenin talep kaynağından alınır. Sonradan değiştirilirse soru listesi değişir:
  yeni alt kategoride olmayan soruların cevapları silinmez, listede görünmez ve özete katılmaz (kaynak geri alınırsa geri gelir).
- **Zorunluluk:** `Required` (Zorunlu) ya da `Conditional` (Duruma Bağlı). Duruma bağlı soru, projeye uymuyorsa `NotApplicable` seçilerek kapatılır.
  Formun **tamamlanmış** sayılması için bütün zorunlu soruların bir seçeneği olmalıdır. Duruma bağlı sorular tamamlanmayı engellemez.
  Zorunluluk sütunu olmayan formlarda (iç onay) her soru zorunlu sayılır. Seçenek seçilmeden yalnızca not yazılan soru cevaplanmış sayılmaz.
- Cevaplar **tek tek** kaydedilir (satır satır doldurulan Excel gibi); bütün formu birden göndermek gerekmez.
- **Eş zamanlı düzenleme:** aynı cevabı aynı anda iki kişi kaydederse son kaydeden kazanır.

## Uç noktalar

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /question-sets` | Soru setleri (kod, ad, kaynak doküman, sürüm) | `200` `QuestionSetDto[]` |
| `GET /question-sets/{setCode}/questions?subcategory=` | Bir alt kategorinin soruları, sırasıyla ve seçenekleriyle (form doldurulmadan önce görmek için) | `200` `QuestionDto[]` |
| `GET /projects/{projectId}/questionnaires/{setCode}` | Projedeki form: başlık bilgileri, sorular, cevaplar ve özet. Hiç cevap yoksa boş cevaplarla döner | `200` `QuestionnaireDto` |
| `PUT /projects/{projectId}/questionnaires/{setCode}` | Başlık bilgilerini kaydet (alt kategori, katılanlar, tarih, onaylayan) | `200` `QuestionnaireDto` |
| `PUT /projects/{projectId}/questionnaires/{setCode}/answers/{questionId}` | Bir sorunun cevabını kaydet ya da boşalt | `200` `QuestionnaireDto` |

Listeler **sayfalanmaz**: bir formda en fazla ~70 soru vardır ve ekran onları bölüm ve gruplara ayırarak tek sayfada gösterir.
Cevap kaydedince bütün form döner, çünkü özet her cevapla değişir.

## DTO'lar

```jsonc
// QuestionSetDto
{ "code": "risk-analysis", "name": "Risk Analiz Formu", "sourceDocument": "ISDLC-Form-Analiz-014", "version": "2.0" }

// QuestionDto
{
  "id": 412,
  "code": "risk-analysis/new-software-project/all/001",   // seed'deki kalıcı anahtar (aşağıda "Seed")
  "no": 1,
  "section": null,                                         // talep analizinde "1-Temel"
  "group": "Kapsam ve Gereksinim",
  "topic": "Kapsam Netliği",                               // yalnızca risk analizinde
  "text": "Talep kapsamı, beklenen çıktılar ve teslimatlar Proje Kapsam Dokümanı'nda yazılı ve talep sahibince teyit edilmiş mi?",
  "requirement": "Required",                               // Required | Conditional | null (formda zorunluluk yoksa)
  "expectedInfo": null,                                    // talep analizinde "Beklenen Bilgi / Çıktı"
  "riskDescription": "Kapsamın yazılı ve teyitli olmaması nedeniyle …",   // yalnızca risk analizinde
  "suggestedAction": "Kapsam ve teslimatlar Proje Kapsam Dokümanı'nda yazılmalı …", // yalnızca risk analizinde
  "reference": "SEI TBQ A.1.b Completeness …",
  "options": [ { "id": 3, "code": "risk-present", "label": "Risk Var", "meaning": "Negative", "isScored": true, "requiresNote": true } ]
}

// QuestionnaireDto
{
  "projectId": 3,
  "set": { /* QuestionSetDto */ },
  "subcategory": "External",
  "participants": "Elif Yılmaz, Müşteri BT",
  "assessedOn": "2026-11-11",
  "method": "Yüz yüze toplantı",                          // talep analizinde "Görüşme Yöntemi"; diğerlerinde boş
  "approvedBy": null,                                     // iç onayda onaylayan (UserSummaryDto), diğerlerinde boş
  "approvedOn": null,
  "questions": [
    {
      "question": { /* QuestionDto */ },
      "answer": {                                          // cevaplanmadıysa null
        "optionId": 3,
        "text": null,                                      // talep analizinde paydaş yanıtı
        "note": "ERP servis dokümanı istendi, gelmedi.",   // açık konu / risk nedeni / açıklama
        "probability": 2,                                  // yalnızca puanlanan risk cevabında, 1–3
        "severity": 3,
        "updatedBy": { "id": 1, "fullName": "Elif Yılmaz" },
        "updatedAt": "2026-11-11T09:12:00Z"
      }
    }
  ],
  "summary": {
    "listed": 46, "answered": 12, "requiredUnanswered": 19, "isComplete": false,
    "byMeaning": { "complete": 6, "partial": 1, "open": 2, "negative": 3, "notApplicable": 0 },
    "missingNote": 1                                       // not ister seçenekte not yazılmamış cevap
  }
}

// SaveQuestionnaireDto (PUT .../questionnaires/{setCode})
{ "subcategory": "External", "participants": "Elif Yılmaz, Müşteri BT", "assessedOn": "2026-11-11", "method": null,
  "approvedByUserId": null, "approvedOn": null }

// SaveAnswerDto (PUT .../answers/{questionId}) — bütün alanlar null ise cevap boşaltılır
{ "optionId": 3, "text": null, "note": "ERP servis dokümanı istendi, gelmedi.", "probability": 2, "severity": 3 }
```

| Alan | Kural | Hata mesajı |
| --- | --- | --- |
| `optionId` | Sorunun setine ait bir seçenek olmalı | "Seçilen cevap bu soruya ait değil." |
| `text` | İsteğe bağlı, en fazla 4000 karakter | "Yanıt en fazla 4000 karakter olabilir." |
| `note` | İsteğe bağlı, en fazla 2000 karakter. Seçeneği not isteyen cevaplarda zorunlu değildir ama özette `missingNote` olarak sayılır (formdaki gibi uyarı, engel değil) | "Not en fazla 2000 karakter olabilir." |
| `probability`, `severity` | Yalnızca puanlanan seçenekte, 1–3; puanlanmayan seçenekte gönderilirse yok sayılmaz, 400 döner | "Olasılık 1 ile 3 arasında olmalıdır.", "Olasılık ve şiddet yalnızca puanlanan cevaplarda girilir." |
| `questionId` | Formun iş tipi ve alt kategorisinde listelenen bir soru olmalı | "Soru bu formda yer almıyor." (404) |
| `subcategory` | `Internal`, `External`, `Affiliated` | "Alt kategori seçilmelidir." |
| `method` | İsteğe bağlı, en fazla 200 karakter (talep analizinde görüşme yöntemi) | "Görüşme yöntemi en fazla 200 karakter olabilir." |
| `approvedByUserId` | İsteğe bağlı; aktif bir kullanıcı | "Seçilen onaylayan aktif bir kullanıcı değil." |

## Formlara özgü sonuçlar

Her formun sonucunu formun sahibi kendi PR'ında hesaplar (`QuestionnaireDto.result` alanı seviye ve uygunlukla birlikte kalktı).
Hesaplar saf kural sınıflarında yazılır ve her kombinasyonda veritabanısız test edilir (AGENTS.md Bölüm 9). Eşikler seed'den
okunur, koda yazılmaz.

| Set | Sonuç | Kural (formdan) | İş |
| --- | --- | --- | --- |
| `request-analysis` | Açık konular | `Open` ve `Partial` cevaplar; tek tıkla Açık Konular'a aktarılır. Ayrı uç noktadır (aşağıda "Talep Analizi (E3)") | E3 |
| `risk-analysis` | Risk özeti | Puanlanan her cevapta derece = olasılık × şiddet (1–9). Seviye: 1 Hafif (C), 2 Tolere Edilebilir (C), 3–4 Orta Dereceli (B), 6 Yüksek Risk (A), 9 Tolere Edilemez (A). Özet: seviyelere göre sayı, en yüksek derece, ortalama derece, puanı eksik satır. Ölçek Risks modülüyle ortaktır (B3) | B4 |
| `internal-approval` | Uygunluk oranı | Uygun / (Listelenen − Uygulanamaz). `Partial`, `Negative`, `NotApplicable` cevaplarda açıklama beklenir | D7 |

## Talep Analizi (E3)

Kaynak: Talep Anlama Soru Listesi (ISDLC-Doküman-Analiz-002, v2). Kullanıldığı adımlar: yeni yazılım projesi 6 ve ek geliştirme 4,
"Talep anlaşılır" ("… soru listesi yanıtlanır; … aksiyon gerektiren konular Açık Konular Listesi'ne işlenir").

**Ekran:** proje detayında **Talep Analizi** sekmesi. Ortak bileşen (`app-questionnaire`, `setCode="request-analysis"`) formun üç adımını
gösterir: görüşme bilgileri (katılanlar, görüşme tarihi, **görüşme yöntemi**), alt kategori, sorular. Altında **Açık konular** paneli:
"Açık Konu Var" ya da "Kısmen Yanıtlandı" denen sorular ve "Açık Konular'a aktar" düğmesi.

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /projects/{projectId}/request-analysis/open-items` | Listelenen sorulardan cevabı `Open` ya da `Partial` olanlar, form sırasıyla, aktarıldıkları açık konuyla | `200` `RequestAnalysisOpenItemDto[]` |
| `POST /projects/{projectId}/request-analysis/open-items/{questionId}/open-issue` | Sorunun cevabını Açık Konular'a aktarır (cevap başına bir kez) | `200` `RequestAnalysisOpenItemDto` |

```jsonc
// RequestAnalysisOpenItemDto
{ "questionId": 812, "no": 12, "section": "1-Temel", "group": "Hedef Durum", "text": "Süreçte uygulanması gereken iş kuralları …?",
  "meaning": "Open", "optionLabel": "Açık Konu Var", "answerText": "Birim müdürü dönecek.", "note": "Onay akışı netleşmedi.",
  "openIssue": { "id": 41, "code": "AK-004", "status": "Open" } }   // aktarılmadıysa null
```

| # | Karar |
| --- | --- |
| E3-1 | Aktarılan kayıt: tür **Soru** (`Question`), konu = sorunun metni (300 karakteri aşarsa "…" ile kısaltılır), açıklama = "Talep Analizi · soru 12 (Hedef Durum): Açık Konu Var", açık konu / eksik bilgi ve paydaş yanıtı, satır satır. Durum **Açık**, termin boş |
| E3-2 | Sorumlu: projenin **talebi ileten kişisi** (`OwnerName`), çünkü müşteri dönüşü bekleniyor (formdaki kural: "Müşteri dönüşü bekleniyor"). Açık Konular'dan değiştirilebilir |
| E3-3 | Kayıt, cevabına `OpenIssue.SourceQuestionAnswerId` ile bağlıdır (tutanaktaki `SourceMeetingId` gibi); bir cevap bir kez aktarılır (benzersiz indeks). Panel aktarılan kaydın kodunu ve güncel durumunu gösterir |
| E3-4 | Görüşme yöntemi serbest metindir (`Questionnaire.Method`, en fazla 200); formda tek hücre ("Görüşme Tarihi & Yöntemi") ve seçenek listesi yok. Ortak bileşen alanı yalnızca `methodLabel` verilince gösterir; diğer formlar etkilenmez |

| Durum | Kod | Mesaj |
| --- | --- | --- |
| Cevap açık değil ya da soru cevaplanmamış | `400` | "Yalnızca "Açık Konu Var" ya da "Kısmen Yanıtlandı" cevabı verilen sorular Açık Konular'a aktarılır." |
| Soru bu formda yok | `404` | "Soru bu formda yer almıyor." |
| Zaten aktarıldı | `409` | "Bu soru zaten Açık Konular'a aktarıldı (AK-004)." |
| Proje aktif değil | `409` | "Proje aktif değil; kayıt eklenemez veya değiştirilemez." |

## Seed

- Her soru seti bir JSON dosyasıdır: `Isdlc.Infrastructure/Seed/question-sets/{setCode}.json`. Formun Excel'inden bir kez
  çıkarılır; **şablon dosyası repoya konmaz**, yalnızca soru satırları, seçenekler ve eşikler alınır.
- Her sorunun **kalıcı bir anahtarı** vardır: `{set}/{iş tipi}/{alt kategori ya da all}/{no}` (`risk-analysis/new-software-project/all/001`).
  Cevaplar soruya bu anahtar üzerinden bağlıdır; analistler formu güncelleyince dosya değişir ve uygulama açılırken eşitlenir:
  - metin, grup, zorunluluk, yardımcı metin ve seçenek etiketi değişikliği → yerinde güncellenir, cevaplar korunur;
  - yeni soru → eklenir;
  - dosyadan çıkan soru → silinmez, **pasif** olur (yeni formda listelenmez; eski cevabı Kayıt Geçmişi'nde kalır).
- Dosyalar işleme alınmadan önce doğrulanır: tekrar eden anahtar, ortak seçeneği olmayan set, eşiklerde boşluk ya da çakışma → uygulama açılmaz ve hata loga yazılır.

```jsonc
// question-sets/risk-analysis.json (kısaltılmış)
{
  "code": "risk-analysis", "name": "Risk Analiz Formu", "sourceDocument": "ISDLC-Form-Analiz-014", "version": "2.0",
  "options": [ { "code": "risk-present", "label": "Risk Var", "meaning": "Negative", "isScored": true, "requiresNote": true } /* … */ ],
  "bands": [                                    // formlara özgü eşikler; hesabı ilgili işin kural sınıfı yapar
    { "section": null, "title": "Risk derecesi", "ranges": [ { "min": 1, "max": 1, "result": "Hafif", "priority": "C" } /* … */ ] }
  ],
  "questions": [
    { "workType": "new-software-project", "subcategory": null, "no": 1, "order": 1, "group": "Kapsam ve Gereksinim",
      "text": "Talep kapsamı, beklenen çıktılar ve teslimatlar Proje Kapsam Dokümanı'nda yazılı ve talep sahibince teyit edilmiş mi?",
      "reference": "SEI TBQ A.1.b …" }
  ]
}
```

## Hata durumları

| Durum | Kod | Örnek `detail` |
| --- | --- | --- |
| Proje veya soru seti bulunamadı | `404` | "Soru seti bulunamadı." |
| Soru bu formda yok | `404` | "Soru bu formda yer almıyor." |
| Seçenek bu soruya ait değil | `400` | "Seçilen cevap bu soruya ait değil." |
| Proje aktif değil | `409` | "Proje aktif değil; kayıt eklenemez veya değiştirilemez." |
| İki kişi formu aynı anda ilk kez kaydetti | `409` | "Form bu arada başka biri tarafından kaydedildi. Sayfayı yenileyin." |

## Kod yerleşimi

| Katman | Dosyalar |
| --- | --- |
| `Isdlc.Domain/QuestionBank/` | `QuestionSet`, `Question`, `QuestionOption`, `Questionnaire`, `QuestionAnswer`, enum'lar |
| `Isdlc.Application/QuestionBank/` | `IQuestionBankService` (sorular), `IQuestionnaireService` (proje formları), DTO'lar, `QuestionnaireRules` (listeleme, tamamlanma, özet; saf) |
| `Isdlc.Infrastructure/QuestionBank/` | EF yapılandırmaları, `QuestionSetSeeder` (JSON doğrulama ve eşitleme) |
| `Isdlc.Infrastructure/Seed/question-sets/` | `request-analysis.json`, `risk-analysis.json`, `internal-approval.json` |
| `Isdlc.Api/Controllers/` | `QuestionSetsController`, `QuestionnairesController`, `RequestAnalysisController` (E3) |
| `Isdlc.Application/QuestionBank/` (E3) | `IRequestAnalysisService`, `RequestAnalysisService`, `RequestAnalysisRules` (saf) |
| `frontend/src/app/features/request-analysis/` (E3) | Talep Analizi sekmesi ve açık konular paneli |
| `frontend/src/app/shared/question-bank/` | Ortak bileşen: bölüm ve gruplara ayrılmış soru listesi, satır satır cevap, özet şeridi. Üç sekme bunu kullanır |

## Ortak ekran bileşeni

Üç sekme aynı bileşeni kullanır; sekme yalnızca kendi sonucunu (oran, risk özeti) yanına ekler.

```html
<app-questionnaire [projectId]="p.id" setCode="request-analysis" [readOnly]="readOnly()"
    [sectionTitles]="{ '1-Temel': 'Temel bilgiler' }" (changed)="form.set($event)" />
```

| Girdi / çıktı | Ne işe yarar |
| --- | --- |
| `projectId`, `setCode` | Hangi projenin hangi formu |
| `readOnly` | Proje aktif değilse `true`: form görüntülenir, değiştirilemez |
| `sectionTitles` | Bölüm kodlarına ad (`'1-Temel'` → "Temel bilgiler"); verilmezse kod gösterilir |
| `dateLabel` | Tarih alanının adı (varsayılan "Tarih"; talep analizinde "Görüşme tarihi") |
| `methodLabel` | Verilirse başlıkta yöntem alanı çıkar (talep analizinde "Görüşme yöntemi"); verilmezse alan yok |
| `changed` | Form yüklendiğinde ve her kayıttan sonra bütün form (`Questionnaire`); sekme sonucunu bundan hesaplar ya da gösterir |

Bileşen: başlık (alt kategori, katılanlar, tarih), yapışkan özet şeridi (tamamlandı / bekleyen zorunlu, cevaplanan, anlamlara göre sayılar,
eksik açıklama), "Yalnızca cevaplanmamışlar" süzgeci, bölüm ve gruplara ayrılmış sorular. Her tıklama hemen kaydedilir; seçili seçeneğe
yeniden tıklamak onu kaldırır. Puanlanan cevapta olasılık / şiddet (1–3) ve derece, talep analizinde paydaş yanıtı, seçenek seçilince not
alanı çıkar. Not ve yanıt alan terk edilince kaydedilir. Onaylayan seçimi (iç onay) D7'de eklenir.

## Uygulama sırası (her biri ayrı PR)

1. Bu doküman (ekip onayı)
2. Entity'ler, migration, seeder ve dört setin JSON dosyaları (Excel'den çıkarma betiği repoya konmaz; dosyaların formlarla aynı olduğunu `QuestionSetFileTests` doğrular) ✅
3. Servisler ve API; `QuestionnaireRules` testleri ✅
4. Ortak ekran bileşeni (`shared/question-bank`) ✅

## Faz 8 · B6: Soru seti düzenleme

Durum: **uygulandı.** Sözleşme #219; `WorkType`'ın kalkması ve beş boş set #221; düzenleme API'si #222; **Yönetim → Soru Setleri**
ekranı (`features/question-bank`) #223; çapraz testler #224. Sorumlu: Baran. Plan: [phase-8-plan.md](phase-8-plan.md) → karar 24, B6.
Çapraz testler: Erva.

Faz 8 ile yeni şirkete şablon kopyalanmıyor (karar 15). Soru setleri de bu yüzden boş geliyor; soruları şirket yöneticisi
**Yönetim → Soru Setleri** ekranından girer. Bu bölüm yukarıdaki "Ortak kurallar"ın ilk maddesini değiştirir: soru bankası artık
yalnızca seed'den yüklenmez, **şirket yöneticisi de düzenler**. Ithinka'nın soruları olduğu gibi kalır.

### B6-1. Üç set türü sabittir, her şirkette hazır ve boş durur

`level` ve `customer-fit` başta beş setin ikisiydi; `RemoveAssessment` ile kalktılar.

| Kod | Ad | Ortak seçenekler (anlamları sabit) | Eşik |
| --- | --- | --- | --- |
| `request-analysis` | Talep Anlama Soru Listesi | `Complete`, `Partial`, `Open`, `NotApplicable` | — |
| `risk-analysis` | Risk Analiz Formu | `Negative` (puanlanır), `Open` (puanlanır), `Complete`, `NotApplicable` | Risk derecesi |
| `internal-approval` | Gereksinimler İç Onay Kontrol Listesi | `Complete`, `Partial`, `Negative`, `NotApplicable` | — |

- Set türleri **eklenmez ve silinmez**: ekranlar (Talep Analizi, Riskler, Gereksinimler) bu kodlara bakar.
- **Yeni şirket açılınca** üç set soru olmadan oluşturulur: ad, ortak seçenekler (anlamları ve bugünkü etiketleriyle)
  ve eşikler (bugünkü aralıklarla). Soru yoktur; formlar boş listeyle açılır. `TenantService.CreateAsync` aynı transaction'da yapar.
- **Bugün setleri olmayan şirketler** (B8'den sonra açılanlar) eksik setleri uygulama açılırken aynı biçimde alır
  (`DatabaseInitializer`, Ithinka dışındaki her şirket; setleri tam olan şirkete yazılmaz). Setleri oluşturan tek yer
  `IQuestionSetDefaults` (`QuestionSetDefaults`): seed dosyalarından adı, ortak seçenekleri ve eşikleri alır, soruları
  almaz. Bu kopyaların `TemplateCode`'u boştur; şablon eşitlemesi onlara dokunmaz.
- Ortak seçeneklerin ve eşik sonuçlarının **anlamı sabittir**, çünkü özetler ve sonuçlar (`QuestionnaireRules`, risk özeti)
  anlama bakar. Yönetici yalnızca etiketleri ve aralıkları değiştirir (B6-3, B6-4).

### B6-2. Sorular

Şirket yöneticisi bir sete soru ekler, düzenler, sıralar ve pasife alır.

| Alan | Kural |
| --- | --- |
| `subcategory` | `Internal`, `External`, `Affiliated` ya da boş (bütün alt kategoriler) |
| `section` | İsteğe bağlı, en fazla 50 |
| `group`, `topic` | En fazla 200; `topic` yalnızca risk analizinde (diğer setlerde gönderilirse saklanmaz) |
| `text` | Zorunlu, en fazla 1000 |
| `requirement` | `Required` ya da `Conditional`; boşsa her soru zorunlu sayılır (bugünkü kural) |
| `expectedInfo`, `riskDescription`, `suggestedAction` | İsteğe bağlı, en fazla 2000 |
| `reference` | İsteğe bağlı, en fazla 1000 (kolonun sınırı) |
| `isActive` | Pasif soru yeni formlarda listelenmez; verilmiş cevabı ve geçmişi kalır |

- **Soru silinmez**, pasife alınır (bugünkü seed kuralıyla aynı).
- **Numara (`No`)** sette en büyük + 1 olarak verilir, değişmez; ekranda soru numarası olarak görünür. **Sıra (`Order`)** ayrı tutulur.
- **Kalıcı anahtar (`Key`)**: ekrandan eklenen soru `"{set}/custom/{no:000}"` alır. Seed'den gelenlerin anahtarı değişmez.
- **Cevaplanmış soru düzenlenebilir.** Metin, grup ve yardımcı metin değişikliği cevabı bozmaz. Seçenekler setin ortak
  seçenekleridir; soruda seçenek düzenlenmez (B6-3).
- Alt kategori değişirse soru yeni alt kategoride listelenir; eski alt kategorideki formların cevapları silinmez, listede
  görünmez (bugünkü alt kategori kuralıyla aynı).

### B6-3. Ortak seçenekler

Yönetici yalnızca **etiketi** ve **açıklama beklenir** işaretini (`requiresNote`) değiştirir.
Seçenek eklenmez, kaldırılmaz; anlamı (`meaning`) ve puanlanması (`isScored`) değişmez.

### B6-4. Eşikler

Yönetici eşiklerin yalnızca **aralıklarını** (`min`, `max`) değiştirir; sonuçlar sabittir. Aralıklar tam sayıdır, sırayla birbirini
izler, boşluk ve çakışma olmaz (seed dosyasındaki doğrulamanın aynısı, `QuestionSetFileValidator`).

### B6-5. Ithinka ve şablon eşitlemesi

Bir set ekrandan düzenlenince `IsCustomized = true` olur ve uygulama açılırken `Seed/question-sets` dosyasıyla eşitlenmez
(Faz 6 kuralı). Bir kez düzenlenen set yeniden eşitlemeye bağlanmaz. Seed dosyaları yalnızca Ithinka'nındır (karar 15a).

### B6-6. İş tipi (`WorkType`) kalkar

- `Question.WorkType` ve `Questionnaire.WorkType` kolonları ile `?workType=` sorgusu ve `QuestionnaireDto.workType` alanı kalkar
  (migration `RemoveQuestionWorkType`). Sorular yalnızca alt kategoriye göre listelenir. Seed dosyasındaki `workType` alanı yok sayılır; kalıcı anahtarlar
  değişmez.
- **Davranış aynı kalır:** bugün süreç iyileştirme kayıtları (`ProjectKind.Improvement`) `process-improvement` iş tipine düşüyor ve
  o tipte soru olmadığı için formları boş. Bundan sonra kural açıktır: **formlar yalnızca talep projelerinde** listelenir
  (`QuestionnaireRules.HasForms(kind)`); süreç iyileştirme kaydında liste boştur, cevap 404'tür.

### B6-7. Uç noktalar

Hepsi **Şirket Yöneticisi** ister (`IsTenantAdmin`; değilse 403 "Bu işlem için şirket yöneticisi olmalısınız."). Okuma uçları
bugünkü gibi herkese açıktır.

| İstek | Açıklama | Cevap |
| --- | --- | --- |
| `GET /question-sets/{setCode}/edit` | Düzenleme görünümü: set, ortak seçenekler, eşikler, **pasifler dahil** bütün sorular ve her sorunun cevap sayısı | `200` `QuestionSetEditDto` |
| `PUT /question-sets/{setCode}` | Ortak seçenek etiketleri ve `requiresNote`, eşik aralıkları | `200` `QuestionSetEditDto` |
| `POST /question-sets/{setCode}/questions` | Soru ekler (sona) | `201` `QuestionSetEditDto` |
| `PUT /question-sets/{setCode}/questions/{questionId}` | Soruyu düzenler | `200` `QuestionSetEditDto` |
| `PUT /question-sets/{setCode}/order` | `{ "questionIds": [...] }`: setin bütün sorularının yeni sırası | `200` `QuestionSetEditDto` |

Her yazma bütün düzenleme görünümünü döner (ekran tek istekle yenilenir). Eş zamanlı düzenleme: son kaydeden kazanır.

### B6-8. Hata mesajları

| Durum | Kod | Mesaj |
| --- | --- | --- |
| Set bulunamadı | 404 | "Soru seti bulunamadı." |
| Soru bu sette yok | 404 | "Soru bulunamadı." |
| Eşiklerde boşluk ya da çakışma | 400 | "Aralıklar boşluksuz ve çakışmasız olmalıdır." (`errors.bands`) |
| Eşiklerin bölümü ya da aralık sayısı farklı | 400 | "Eşiklerin bölümleri ve aralık sayıları değiştirilemez; yalnızca aralıklar değişir." (`errors.bands`) |
| Ortak seçenek bu sette yok | 400 | "Seçenek bu sette yok." (`errors.sharedOptions`) |
| Sıra listesi setin sorularıyla aynı değil | 400 | "Sıra listesi setin bütün sorularını bir kez içermelidir." |

### B6-8a. DTO'lar

```jsonc
// QuestionSetEditDto — GET /question-sets/{setCode}/edit ve her yazmanın cevabı
{
  "set": { "code": "risk-analysis", "name": "Risk Analiz Formu", "sourceDocument": "…", "version": "…" },
  "isCustomized": true,                 // ekrandan düzenlendi; şablon eşitlemesi dokunmaz (B6-5)
  "sharedOptions": [
    { "id": 12, "code": "risk-present", "label": "Risk Var", "meaning": "Negative", "isScored": true, "requiresNote": true, "answerCount": 31 }
  ],
  "bands": [                            // eşiği olmayan sette boş liste
    { "section": null, "title": "Risk derecesi", "ranges": [ { "min": 1, "max": 1, "result": "Hafif", "priority": "C" } ] }
  ],
  "questions": [                        // sıraya göre, pasifler dahil
    { "id": 301, "code": "custom/001", "no": 1, "order": 1, "subcategory": null, "section": null, "group": null, "topic": "Bütçe",
      "text": "Bütçe belli mi?", "requirement": null, "expectedInfo": null, "riskDescription": null, "suggestedAction": null,
      "reference": null, "isActive": true, "answerCount": 4 }
  ]
}

// UpdateQuestionSetDto — PUT /question-sets/{setCode}; gönderilmeyen liste değişmez
{
  "sharedOptions": [ { "id": 12, "label": "Risk mevcut", "requiresNote": true } ],   // yalnızca listelenenler değişir
  "bands": [ { "section": null, "ranges": [ { "min": 1, "max": 2 }, { "min": 3, "max": 3 }, { "min": 4, "max": 5 }, { "min": 6, "max": 8 }, { "min": 9, "max": 9 } ] } ]
}                                                                                     // bütün bölümler, setteki sırayla

// SaveQuestionDto — POST …/questions, PUT …/questions/{questionId}
{
  "subcategory": null, "section": null, "group": null, "topic": "Bütçe", "text": "Bütçe belli mi?", "requirement": null,
  "expectedInfo": null, "riskDescription": null, "suggestedAction": null, "reference": null, "isActive": true
}

// ReorderQuestionsDto — PUT …/order
{ "questionIds": [303, 301, 302] }
```

- Servis: `IQuestionSetEditService` (`QuestionSetEditService`), saf kurallar `QuestionSetEditRules`.

### B6-9. Testler

- Saf kurallar (`QuestionSetEditRules`): eşik aralıkları, sıra listesi, kalıcı anahtar; veritabanısız.
- Veritabanı: yeni şirkette üç boş set; soru ekle, düzenle, pasife al, sırala; soru ve seçenek başına cevap sayısı; Ithinka setinin
  `IsCustomized` olması ve açılış eşitlemesinin ona dokunmaması; süreç iyileştirme kaydında formun boş kalması.
- Ayrım (B10): A şirketinin soru seti B'de görünmez ve B düzenleyemez.

### B6-10. Uygulama sırası (her biri ayrı PR)

1. Bu bölüm (ekip onayı)
2. `WorkType`'ın kaldırılması (B6-6) ve şirketlerde beş boş setin oluşması (B6-1); migration
3. Düzenleme API'si ve kuralları (B6-2 – B6-5, B6-7, B6-8)
4. **Yönetim → Soru Setleri** ekranı (`/admin/question-sets`): set seçimi, soru listesi (pasifler soluk, cevap sayısıyla), soru
   formu (`app-question-form`), yukarı / aşağı sıralama, ortak seçenekler ve eşikler. Eşik sonuçları formdaki gibi yazılır
   ("Hafif", "Yüksek Risk").

### B6 ekip onayı bekleyen kararlar

1. Set türleri ve ortak seçeneklerin anlamları sabit; yönetici etiket, aralık ve soruları değiştirir (B6-1, B6-3, B6-4).
2. Yeni şirkette setler soru olmadan ama ortak seçenekleri ve bugünkü aralıklarıyla oluşur (B6-1). Alternatif: aralıklar da boş gelir
   ve yönetici girene kadar sonuç hesaplanmaz.
3. ~~Cevabı olan seçenek kaldırılamaz, yalnızca soru pasife alınır (B6-2).~~ Soruya özgü seçenekler `RemoveAssessment` ile kalktı.
4. Düzenlenen Ithinka seti şablon eşitlemesinden çıkar (B6-5).

## Ekip onayı bekleyen kararlar

1. **Formlar tek yapıda** tutulur; formların farkları seçenek anlamı (`OptionMeaning`) ve formlara özgü sonuç hesabıyla karşılanır.
2. **Alt kategori = talep kaynağı** (`RequestSource`). D1'de `Affiliated` (İlişkili şirket) eklenince üç alt kategori de çalışır. *(Dide)*
3. ~~**İş tipi = akışın anahtarı** (`ProcessFlow.Code`).~~ Faz 8 · B6-6: iş tipi kalktı; formlar yalnızca talep projelerinde
   (`ProjectKind.Request`) listelenir, sorular alt kategoriye göre seçilir.
4. ~~**Ek geliştirme akışının (`add-on`) soru seti yok.**~~ Faz 8: akış yok; ek geliştirme bir talep projesidir ve şirketin
   setlerini kullanır.
5. **Cevaplar tek tek kaydedilir** ve her kayıt bütün formu (özetiyle) döndürür.
6. **Dosyadan çıkan soru silinmez, pasif olur;** cevabı ve geçmişi korunur.
7. **Not ve açıklama uyarıdır, engel değildir** (formlarda da öyle): eksikleri özet sayar, kaydı durdurmaz.
8. ~~**Müşteri Uygunluk Anketi (006)** B2'de beşinci set olarak eklenecek.~~ Eklendi, sonra Seviye Belirleme ile birlikte
   kaldırıldı (`RemoveAssessment`).
