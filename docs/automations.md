# Otomasyonlar

Otomasyon, bir kayıt açıldığında yapay zekâ asistanının **kendiliğinden** çalışıp öneri yapmasıdır. Asistan karar vermez ve
kayıt oluşturmaz: önerisi kaydın üstünde bir kart olarak görünür, bir kişi uygular ya da kapatır.

Volobox'taki iş akışlarından (playbook) alındı. Farkı şu: Volobox'ta şirket serbest metinle playbook yazar ve ajan araçları
kendisi çağırır. Specta'da otomasyonlar **sabit bir katalogdur**: görevleri, prompt'ları ve kontrolleri koddadır; şirket
yalnızca açar ya da kapatır.

## 1. Katalog

| Otomasyon | `AutomationKind` | Ne zaman çalışır | Öneri nerede görünür |
| --- | --- | --- | --- |
| Talep ön değerlendirmesi | `RequestTriage` | Talep açıldığında (`Değerlendirmede`) | Talebin Genel sekmesinde "Ön değerlendirme" kartı |
| Tutanaktan karar ve aksiyon önerisi | `MeetingActions` | Tutanak açık konusuz kaydedildiğinde | Tutanak ayrıntısında "Asistanın önerileri" kartı |

Her otomasyonun "Yapar" ve "Asla yapmaz" listeleri `AutomationRules.Catalog`'dadır ve menüde gösterilir. Yeni otomasyon
eklemek: `AutomationKind`'a değer, katalog satırı, `AiAssistant`'a değer, bir `IAutomationHandler` (aşağıda 3) ve kartı.

**Merkezi "Onaylar" ekranı** (bütün kartların tek listede toplanması) ikinci adımdır; bugün kartlar kayıtların üstündedir.

## 2. Açma ve kapama

- Her şirket her otomasyonu ayrı açar (`AutomationSetting`: şirket ve tür başına bir satır). **Satır yoksa kapalıdır**: yeni şirket
  ve yeni otomasyon kapalı başlar.
- Yalnızca Şirket Yöneticisi değiştirir (`PUT /automations/{kind}`; başkasına 403).
- Otomasyon açık olsa da şirketin yapay zekâ anahtarları (`AiEnabled`, `AiDataSharingAllowed`) kapalıysa ya da aylık token sınırı
  dolduysa çalışmaz (`AgentGate`). Menü bunu söyler.
- Açmak eski kayıtları işlemez: yalnızca son 24 saatte açılmış kayıtlar sıraya girer (`AutomationRules.NewRecordWindow`).

## 3. Nasıl çalışır

Ortak kısım `AutomationRunner`'dadır, her otomasyonun kendi işi `IAutomationHandler`'dadır (`RequestTriageService`,
`MeetingActionsService`; ikisi aynı zamanda kartın servisidir).

`AutomationWorker` (Infrastructure) 20 saniyede bir, aktif ve yapay zekâ anahtarları açık her şirket için o şirket olarak
(`ITenantContext.Use`):

1. **Sıraya alma:** açık her otomasyonun `QueueAsync`'i yeni kayıtlar için `AutomationRun` (`Pending`) ekler. Kayıt başına bir
   çalıştırma (`Kind`, `ProjectId`, `MeetingId` benzersiz).
2. **Çalıştırma:** bekleyenleri (her geçişte en fazla 10) kaydı oluşturan kullanıcı adına çalıştırır (`IBackgroundUser.ActAs`):
   kullanım kaydı (`AiUsage`) o kişiye yazılır, şirketin modeli ve token sınırı geçerlidir.
3. **Hata:** servis cevap vermezse çalıştırma `Pending` kalır ve sonraki geçişte yeniden denenir; 3 denemeden sonra `Failed` olur
   (`AutomationRules.MaxAttempts`), kart hatayı ve "Tekrar dene"yi gösterir.
4. Kayıt asistan ona ulaşmadan değiştiyse (talep karara bağlandı, tutanağa açık konu eklendi) servis çağrılmaz, çalıştırma `Done`
   olur ve kart görünmez.

Sonuç `AutomationRun.Result`'ta JSON olarak durur (her otomasyonun kendi biçimi). Kişinin kararı `Resolution` (`Applied`,
`Dismissed`), `ResolvedById`, `ResolvedAt`'tadır.

Ayarlar (`Automations` bölümü): `Enabled` (varsayılan `true`), `IntervalSeconds` (varsayılan 20). `Agents:ServiceUrl` boşsa
hiçbir şey yapmaz. Testlerde çalışmaz; testler çalıştırıcıyı doğrudan çağırır.

**Bildirim** `INotificationService.NotifyFromAssistantAsync` ile gider: kaydı oluşturan kişi de alır, çünkü işlem onun değil
asistanın.

## 4. Otomasyonlar

### 4.1 Talep ön değerlendirmesi

Asistanın üç cevabı:

| Sonuç | Ne zaman | Kartta ne görünür |
| --- | --- | --- |
| **Karara hazır** (`Ready`) | Kimin neyi neden istediği anlaşılıyor | Tür boşsa (`Emin değilim`) ya da açıkça yanlışsa önerilen tür. Tür doğruysa **kart görünmez** |
| **Bir bilgi eksik** (`MissingInfo`) | Karar vermeyi imkânsız kılan tek bir bilgi eksik | Talebi açan kişiye sorulan tek soru |
| **Başka bir taleple aynı olabilir** (`Duplicate`) | Şirketin açık taleplerinden biri aynı işi istiyor | O talebin bağlantısı. Hiçbir talep kapatılmaz ya da birleştirilmez |

Asistanın okuduğu: talebin numarası, başlığı, açıklaması, türü, önceliği, bitiş tarihi; şirketin diğer açık talepleri ve projeleri
(en yeni 100 tanesi; numara, başlık, durum ve açıklamanın ilk 300 karakteri). E-posta, telefon, IBAN ve TC kimlik numarası
modele gönderilmeden maskelenir (`ai/isdlc_ai/masking.py`). Söylenecek bir şey varsa talebi açan kişiye ve atananlara bildirim gider.

API, `/api/v1/projects/{projectId}/triage` (şirketteki herkes):

| İstek | Ne yapar |
| --- | --- |
| `GET` | Kart (`RequestTriageDto`); gösterilecek bir şey yoksa **204** |
| `POST …/apply-type` | Önerilen türü talebe kaydeder (denetim kaydında kişinin adıyla), kart kapanır. Talep kayıt almıyorsa 409, öneri yoksa 400 |
| `POST …/dismiss` | Kartı kapatır; talepte bir şey değişmez |
| `POST …/retry` | `Failed` çalıştırmayı yeniden başlatır; yalnızca talep `Değerlendirmede` iken |

Yapay zekâ servisi: `POST /v1/request/triage` (prompt `request/triage.v1`). Servis ve backend aynı kontrolleri yapar: önerilen tür
şimdiki tür ya da `Emin değilim` olamaz, aynı olduğu söylenen talep gönderilen listede olmalıdır, soru boş olamaz; olmazsa sonuç
"Karara hazır" sayılır.

### 4.2 Tutanaktan karar ve aksiyon önerisi

Tutanak, kararları ve aksiyonları açık konuya aktarılmadan (tutanağa bağlı açık konusu yok) ve özet ya da sonraki adımlarla
kaydedildiyse çalışır. Tutanak formundaki "Asistana sor" düğmesinin ajanını kullanır (`POST /v1/meeting/suggestions`); gönderilen
metin tutanağın gündemi, özeti ve sonraki adımlarıdır.

- Her öneri: tür (karar, aksiyon, soru…), başlık, açıklama, sorumlu (aksiyon için; ekipten bir kişi ya da katılımcılardan biri,
  bulunamazsa uyarı), termin ve tutanaktaki dayanağı. En fazla 20 öneri.
- **"Ekle"** öneriyi tutanağın açık konusu olarak kaydeder (`SourceMeetingId`), formdan eklenen gibi: **karar** kapalı, sorumlusu
  ekleyen kişi, termini toplantı tarihi; diğerleri açık, sorumlusu önerideki kişi (yoksa ekleyen kişi). Sorumluya bildirim gider.
- **"Çıkar"** öneriyi bırakır; **"Kalanları kapat"** kartı kapatır. Bütün öneriler karara bağlanınca kart görünmez.
- Öneri hazır olunca tutanağı yazan kişiye bildirim gider.

API, `/api/v1/projects/{projectId}/meetings/{meetingId}/suggestions` (şirketteki herkes):

| İstek | Ne yapar |
| --- | --- |
| `GET` | Kart (`MeetingActionsDto`); gösterilecek bir şey yoksa **204** |
| `POST …/items/{index}/add` | Öneriyi açık konu olarak kaydeder; proje kayıt almıyorsa 409, öneri zaten karara bağlandıysa 400 |
| `POST …/items/{index}/dismiss` | Öneriyi bırakır |
| `POST …/dismiss` | Kartı kapatır |
| `POST …/retry` | `Failed` çalıştırmayı yeniden başlatır; proje kayıt alırken |

## 5. Otomasyonlar menüsü

Sol menüde "Proje Kayıtları" altında **Otomasyonlar** (`/automations`). Herkes görür, yalnızca Şirket Yöneticisi açıp kapatır.

- Her otomasyon için kart: ne yaptığı, ne zaman çalıştığı, "Yapar" / "Asla yapmaz", açık/kapalı düğmesi, bu ayki çalıştırma sayısı
  ve token (`AiUsage`, otomasyonun `AiAssistant`'ı), son çalıştırma.
- Yapay zekâ servisi ya da şirketin anahtarları kapalıysa nedeni üstte yazar.
- **Çalıştırmalar** tablosu: zaman, otomasyon, kayıt (bağlantı), durum, sonuç özeti ve kişinin kararı; otomasyona göre süzülür.

| İstek | Ne yapar |
| --- | --- |
| `GET /api/v1/automations` | Katalog (`AutomationListDto`: `aiAvailable`, `aiUnavailableReason`, `canEdit`, `items`) |
| `PUT /api/v1/automations/{kind}` | `{ isEnabled }`; yalnızca Şirket Yöneticisi |
| `GET /api/v1/automations/runs?kind=&page=&pageSize=` | Çalıştırmalar, en yeni önce (`PagedResult<AutomationRunDto>`) |

## 6. Veri

- `AutomationSettings`: şirket ve tür başına bir satır (`IsEnabled`, `UpdatedAt`, `UpdatedById`).
- `AutomationRuns`: kayıt başına bir çalıştırma (`Kind`, `ProjectId`, `MeetingId`, `Status`, `Attempts`, `Result`, `LastError`,
  `ModelName`, `Resolution`, `RowVersion`). Denetim kaydı tutulmaz; asıl değişiklik (talebin türü, eklenen açık konu) kendi kaydının
  denetiminde kişinin adıyla görünür.
- Kurallar `AutomationRules`, `RequestTriageRules`, `MeetingActionsRules`; veritabanısız test edilir.
