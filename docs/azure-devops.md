# Azure DevOps Entegrasyonu — Sözleşme

Specta'daki görevlerin (`WorkItem`, `GRV-001`) Azure Boards'taki işlerle iki yönlü eşitlenmesi: veri modeli, eşitleme
kuralları, uç noktalar, yetkiler, şirket ayrımı ve erişim anahtarının saklanması.
Durum: **onaylandı** (9 Aralık 2026, Baran) ve **uygulandı** (I2–I5). Bu metin uygulamanın son halidir; uygulama sırasında
sözleşmeden ayrılan yerler Bölüm 16'da toplandı. Sorumlu: Baran. Uygulama: I2–I5 (Bölüm 13). Yol haritasındaki yeri: [PLANNING.md](../PLANNING.md) → Faz 9+.

Bütün uç noktalar AGENTS.md Bölüm 7'deki ortak kurallara uyar. Aşağıdaki yollar `/api/v1/` olmadan yazıldı.

## 1. Amaç ve kapsam

İstek: "Specta'da görev açtığımızda Azure DevOps'a da gitsin; Azure'daki değişiklik de Specta'daki görevi değiştirsin."

**Kapsamda**
- Şirket, Azure DevOps organizasyonunu bir kez bağlar (adres + erişim anahtarı).
- Bir Specta projesi bir Azure DevOps projesine bağlanır. Bağlı projede açılan her görev Azure Boards'ta da açılır.
- Başlık, durum, öncelik ve sorumlu iki yönde eşitlenir (Bölüm 4).
- Bağlantıdan önce açılmış görevler istenirse topluca, istenirse tek tek gönderilir.

**Kapsam dışı (bu sözleşmede yok)**
- Azure'da açılan yeni işlerin Specta'ya görev olarak gelmesi (içe aktarma).
- Repo, PR, pipeline durumu; efor ve saat bilgisi.
- Webhook (Azure service hook). Webhook için Specta'nın internetten erişilebilir olması gerekir; bugün lokal çalışıyor.
  Bu yüzden Specta değişiklikleri **kendisi, belli aralıklarla çeker** (Bölüm 5). Kurulum yayına çıkınca webhook eklenebilir.
- Azure DevOps Server (şirket içi kurulum). Yalnızca bulut: `https://dev.azure.com/{org}` ve `https://{org}.visualstudio.com`.
- Aşama (`Milestone`), etiket, bekleme bağlantısı, termin ve ekler eşitlenmez.

**Maliyet:** Azure DevOps'un ücretsiz katmanı (ilk 5 kullanıcı, Boards dahil) ve REST API'si yeterlidir. **Yeni paket yok:**
REST API düz `HttpClient` ile çağrılır; anahtarı şifrelemek için ASP.NET Core'un kendi Data Protection'ı kullanılır.

## 2. Kavramlar

| Ekranda | Kodda | Ne |
| --- | --- | --- |
| Azure DevOps bağlantısı | `AzureDevOpsConnection` | Şirketin organizasyon adresi ve şifreli erişim anahtarı; şirket başına bir tane |
| Projenin Azure bağlantısı | `AzureDevOpsProjectLink` | Specta projesinin bağlı olduğu Azure DevOps projesi ve iş türü |
| Görevin Azure karşılığı | `AzureDevOpsWorkItemLink` | Görevin Azure'daki işin numarası, adresi ve eşitleme durumu |
| Eşitleme durumu | `AzureDevOpsSyncStatus` | `Pending` (Gönderilecek), `Synced` (Eşitlendi), `Failed` (Hata), `Paused` (Durduruldu); saklanmaz, hesaplanır (Bölüm 3) |
| Erişim anahtarı | PAT (Personal Access Token) | Azure DevOps'ta kişinin oluşturduğu anahtar. Gereken izinler: **Work Items (Read & write)**, **Project and Team (Read)** |

Modülün kod adı `Integrations` (backend `Isdlc.*/Integrations/`, frontend `features/integrations/`). İleride
GitHub gibi başka bağlantılar da aynı modüle gelir.

## 3. Veri modeli

Bütün yeni entity'ler `ITenantOwned` uygular, `AuditableEntity`'den türer. Bütün ilişkiler `Restrict`; kayıt silinmez.

### `AzureDevOpsConnection` (tablo `AzureDevOpsConnections`)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id`, `TenantId` | int | `TenantId` benzersiz: şirket başına bir bağlantı |
| `OrganizationUrl` | string | En fazla 200 karakter. Yalnızca `https://dev.azure.com/{org}` ya da `https://{org}.visualstudio.com` (Bölüm 8) |
| `EncryptedToken` | string | En fazla 4000 karakter. Data Protection ile şifreli PAT. **API cevabında hiç yer almaz** |
| `TokenHint` | string | Anahtarın son 4 karakteri (`…a1b2`); ekranda hangi anahtarın girildiğini göstermek için |
| `IsActive` | bool | Kapalıysa hiçbir eşitleme çalışmaz |
| `ActorUserId` | int (FK → User) | Azure'dan gelen değişiklikleri Specta'ya yazan kullanıcı: bağlantıyı son kaydeden Şirket Yöneticisi (Bölüm 5.3) |
| `LastCheckedAt` | `DateTime?` | Bağlantının son başarılı kullanıldığı an |
| `LastError` | string? | En fazla 1000 karakter; Türkçe, ekranda gösterilir. Doluysa eşitleme durur; bağlantı yeniden kaydedilince silinir (5.4) |
| `LastPulledAt` | `DateTime?` | Bütün bağlı projelerin Azure'dan son okunduğu turun başlangıcı; sonraki tur bundan 1 dakika öncesinden okur (5.2). Proje bağlantısında değil burada tutulur: proje bağlantısı `IAudited`, her dakika yazmak denetim kaydına her dakika satır eklerdi |

`IAudited` taşımaz (proje kaydı değil), `TokenHint` dışındaki anahtar bilgisi hiçbir loga yazılmaz.

### `AzureDevOpsProjectLink` (tablo `AzureDevOpsProjectLinks`)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id`, `TenantId`, `ProjectId` | int | `ProjectId` benzersiz: Specta projesi en fazla bir Azure projesine bağlanır |
| `AzureProjectId` | Guid | Azure'daki projenin kimliği (ad değişse de bağlantı kopmaz) |
| `AzureProjectName` | string | En fazla 64 karakter; gösterim için |
| `WorkItemType` | string | En fazla 128 karakter. Görevlerin Azure'da açılacağı iş türü (`Task`, `Issue`, `Product Backlog Item`…); listeden seçilir |
| `AreaPath` | string? | En fazla 256 karakter; boşsa projenin varsayılanı |
| `IsActive` | bool | Bağlantı kaldırılınca `false`; görevlerin bağlantıları durur (`Paused`) ama silinmez |
| `LastSyncedAt` | `DateTime?` | **Kullanılmıyor** (çekmenin başlangıç noktası `AzureDevOpsConnection.LastPulledAt`); kaldırılacak (Bölüm 15) |
| + `AuditableEntity` | | `IAudited`, `IProjectRecord`: bağlama ve kaldırma projenin geçmişinde görünür |

### `AzureDevOpsWorkItemLink` (tablo `AzureDevOpsWorkItemLinks`)

| Alan | Tür | Not |
| --- | --- | --- |
| `Id`, `TenantId`, `ProjectId` | int | |
| `WorkItemId` | int | Benzersiz: görev başına bir satır |
| `AzureProjectId` | Guid | Görevin gönderildiği Azure projesi. Proje bağlantısınınkiyle aynı değilse satır `Paused` |
| `ExternalId` | int? | Azure'daki işin numarası; ilk gönderimden önce boş. `(TenantId, ExternalId)` benzersiz (boş değilse) |
| `ExternalUrl` | string? | En fazla 500 karakter; Azure'daki işin web adresi |
| `ExternalRevision` | int? | Specta'nın son gördüğü ya da yazdığı revizyon; aynı değişikliği iki kez çekmemek için |
| `ExternalState` | string? | En fazla 128 karakter; Azure'daki durumun adı (`Active`, `Doing`…), ekranda gösterilir |
| `ChangeCount` | int | Görevin eşitlenen bir alanı her değiştiğinde artar (5.1) |
| `PushedChangeCount` | int | Gönderim, gönderdiği andaki `ChangeCount`'u yazar |
| `IsFailed` | bool | Gönderimden vazgeçildi (5.4); "Yeniden gönder" kaldırır |
| `Attempts` | int | Art arda Azure'a ulaşılamayan gönderim sayısı; 5 olunca `IsFailed` |
| `LastSyncedAt` | `DateTime?` | Son başarılı gönderim ya da çekme |
| `LastError` | string? | En fazla 1000 karakter; Türkçe. Gönderim hatası ya da Azure'dan gelen durumun uygulanmama nedeni (4.2) |
| + `AuditableEntity` | | `IAudited` **taşımaz**: her eşitleme bir satır yazardı. Görevin kendi değişiklikleri zaten denetim kaydına yazılır |

**Durum saklanmaz, hesaplanır** (`AzureDevOpsSyncRules.StatusOf`), şu sırayla:
`Paused` (proje bu Azure projesine bağlı değil) → `Failed` (`IsFailed`) → `Pending` (`ChangeCount > PushedChangeCount`) →
`Synced`. İki sayaç bir bayrak yerine kullanılır: görev kaydedilirken yalnızca `ChangeCount`, gönderim yalnızca
`PushedChangeCount` yazılır; EF yalnızca değişen kolonu güncellediği için gönderim sırasında yapılan bir değişiklik kaybolmaz.

`WorkItem`'a kolon eklenmez.

## 4. Eşitlenen alanlar

| Specta | Azure | Specta → Azure | Azure → Specta |
| --- | --- | --- | --- |
| `Title` | `System.Title` | Her değişiklikte | Her değişiklikte (300 karakterde kesilir) |
| `Description` | `System.Description` (HTML) | **Yalnızca işi açarken** (satır sonları `<br>` olur) | Hayır |
| `Status` | `System.State` | Her değişiklikte (4.1) | Her değişiklikte (4.1, 4.2) |
| `Priority` | `Microsoft.VSTS.Common.Priority` | `Urgent`=1, `High`=2, `Medium`=3, `Low`=4, `None`=alan boş | 1–4 aynı eşleme; boş = `None`. İş türünde alan yoksa atlanır |
| Sorumlular | `System.AssignedTo` (tek kişi) | İlk eklenen sorumlunun e-postası; sorumlu yoksa boş. Azure kişiyi tanımazsa (400) iş sorumlusuz gönderilir | E-postası şirketin aktif kullanıcısıyla eşleşiyorsa ve zaten sorumlu değilse **eklenir**; diğer sorumlular çıkarılmaz. Azure'da boşaltılması Specta'yı değiştirmez |

Açıklama iki yönlü eşitlenmez, çünkü Azure HTML tutar, Specta düz metin; her turda biçim kaybolurdu.

### 4.1 Durum eşlemesi

Azure'da her sürecin (Basic, Agile, Scrum, CMMI ya da şirketin kendi süreci) durum adları farklıdır; ama her durumun sabit
bir **kategorisi** vardır (`Proposed`, `InProgress`, `Resolved`, `Completed`, `Removed`). Eşleme ada değil kategoriye göre
yapılır; iş türlerinin durumları her turun başında bir kez okunur (`GET {org}/{project}/_apis/wit/workitemtypes`) ve o
turda tekrar okunmaz.

| Specta | → Azure kategorisi (o kategorideki ilk durum) |
| --- | --- |
| `Backlog`, `Todo` | `Proposed` |
| `InProgress` | `InProgress` |
| `InReview` | `Resolved`; iş türünde yoksa `InProgress` |
| `Done` | `Completed` |
| `Canceled`, `Duplicate` | `Removed`; iş türünde yoksa `Completed` |

| Azure kategorisi | → Specta |
| --- | --- |
| `Proposed` | Görev `Backlog` ya da `Todo` ise değişmez; değilse `Todo` |
| `InProgress` | Görev `InProgress` ya da (iş türünde `Resolved` yoksa) `InReview` ise değişmez; değilse `InProgress` |
| `Resolved` | `InReview` |
| `Completed` | `Done` |
| `Removed` | Görev `Canceled` ya da `Duplicate` ise değişmez; değilse `Canceled` |

Kural: **kategori aynıysa Specta'daki durum değişmez.** Kodda: görevin durumu (Specta → Azure tablosuna göre) zaten bu
kategoriye gidiyorsa değişmez (`AzureDevOpsSyncRules.FromCategory`). Böylece iki taraf birbirini sürekli değiştirmez; iş
türünde `Removed` yokken iptal edilmiş görev `Completed`'da iptal kalır, `Removed` varken `Completed` görevi `Done` yapar.

### 4.2 Azure'dan gelen değişiklik Specta'nın kurallarına uyar

Azure'dan gelen durum değişikliği, ekrandan yapılan değişiklikle aynı kurallardan geçer (`WorkItemRules`, work-items.md → 3.1):

- **"Onay gerekir" işaretli görev:** Azure'da tamamlansa bile Specta'da **değişmez**. Bağlantı `LastError`'a
  "Azure'da tamamlandı; görev onay gerektirdiği için Specta'da Onay yetkisi olan biri tamamlamalı." yazılır, durum `Synced`
  kalır. Azure'daki durum geri alınmaz. (Görev Specta'da sonradan değişip gönderilirse Azure'daki durum Specta'nınkine döner.)
- **Beklediği görevler bitmemiş:** `InProgress`, `InReview`, `Done`'a geçiş **uygulanmaz**; mesaj "Azure'daki durum Specta'ya
  yazılmadı. " + ekrandaki mesaj ("Bu görev başlamadan önce şu görevler bitmeli: GRV-003 …") olur.
- Sonra kurala takılmayan bir değişiklik gelince mesaj silinir.
- **Proje kayıt almıyor** (`Postponed`, `Closed`, `Rejected`, `Lost`, `Redirected`): Azure'dan hiçbir değişiklik yazılmaz,
  projenin bağlantısı bu durumda çekilmez.
- Başlık, öncelik ve sorumlu yine yazılır; yalnızca kurala takılan alan atlanır.
- Bildirimler (work-items.md → 7) ekrandan yapılan değişiklikteki gibi gider: sorumlu eklendi, onayınızı bekliyor, artık
  başlayabilir. Metinler `WorkItemService`'tekilerin kopyasıdır; biri değişirse ikisi birlikte değişir.

### 4.3 Çakışma: son değişen kazanır

İki taraf da son eşitlemeden sonra değiştiyse (görev `Pending` iken Azure'da yeni bir revizyon varsa), değişiklik zamanı
daha yeni olan kazanır: Specta'da görevin `UpdatedAt`'ı, Azure'da `System.ChangedDate`. Azure ancak **kesin olarak daha
yeniyse** kazanır (`AzureDevOpsSyncRules.AzureWins`):

- **Azure kazanırsa** Azure'daki değerler göreve yazılır ve `PushedChangeCount = ChangeCount` olur; Specta'nın gönderilmemiş
  değişikliği gönderilmez.
- **Specta kazanırsa** göreve hiçbir şey yazılmaz; Specta'nın değişikliği aynı turda gönderilir ve Azure'dakinin üzerine yazar.

Kaybeden tarafın değişikliği görevin geçmişinde (Specta) ve işin geçmişinde (Azure) görünür. Alan alan birleştirme yapılmaz;
`412` / `test /rev` kullanılmaz.

## 5. Eşitleme nasıl çalışır

### 5.1 Specta → Azure

- Görev değişiklikleri `AzureDevOpsChangeInterceptor` (EF `SaveChangesInterceptor`, `Isdlc.Infrastructure/Integrations/`)
  ile yakalanır; görev modülü entegrasyonu bilmez, hangi servis değiştirirse değiştirsin (form, toplu değişiklik, şablon)
  aynı kural çalışır:
  - Bağlı projede görev **açılınca** aynı kayıtta `AzureDevOpsWorkItemLink` satırı (`ChangeCount = 1`) yazılır.
  - Başlık, durum ya da öncelik değişince, sorumlu eklenip çıkarılınca `ChangeCount` artar. Açıklama, termin, sıra
    değişikliği saymaz.
  - Aynı kayıtta satırın `ExternalRevision`'ı da yazılıyorsa değişiklik Azure'dan gelmiştir (5.2, çekme): sayılmaz ve geri
    gönderilmez.
- İstek Azure'u **beklemez**: görevi kaydetmek Azure kapalıyken de çalışır. Gönderimi arka plan işi yapar (5.2), genelde bir
  dakika içinde.
- Gönderim: `ExternalId` boşsa iş açılır (`POST {org}/{project}/_apis/wit/workitems/${type}`), doluysa güncellenir
  (`PATCH {org}/_apis/wit/workitems/{id}`, JSON Patch). Açılan işe `Specta` etiketi (`System.Tags`) eklenir. Açıklamanın sonuna
  Specta bağlantısı eklenmez: uygulamanın kendi adresini bildiği bir ayar yok.
- Sorumlu Azure organizasyonunda yoksa (400) iş sorumlusuz yeniden gönderilir.
- Bir turda en fazla 200 görev gönderilir; kalanlar sonraki tura kalır. Her görevden sonra kaydedilir, böylece Azure'un
  verdiği numara kaybolmaz ve iş iki kez açılmaz.

### 5.2 Arka plan işi

`AzureDevOpsSyncWorker` (`BackgroundService`, `Isdlc.Infrastructure/Integrations/`). Her turda (varsayılan 60 saniye,
`AzureDevOps:SyncIntervalSeconds`):

1. `Tenants` tablosundan (filtresi yok) aktif şirketler okunur. Her şirket için **yeni bir DI kapsamı** açılır ve
   `ITenantContext.Use(tenantId)` çağrılır; şirketin bağlantısı yoksa, kapalıysa ya da `LastError`'u doluysa atlanır.
   `IgnoreQueryFilters` kullanılmaz.
2. **Önce çek:** kayıt alan her bağlı proje için WIQL ile (`POST {org}/{project}/_apis/wit/wiql?timePrecision=true`)
   projenin `LastPulledAt`'tan 1 dakika önce ve sonra değişen işleri okunur. **Etikete göre süzülmez:** sonuç, Specta'nın
   bağlı işleriyle kesiştirilir (Azure'da etiketi silinen iş de çekilir). Numaralar 200'erli gruplarla okunur
   (`GET {org}/_apis/wit/workitems?ids=…&fields=…&errorPolicy=omit`). Revizyonu `ExternalRevision`'dan büyük olanlar Bölüm
   4'e göre Specta'ya yazılır.
3. **Sonra gönder:** `Pending` satırlar gönderilir (5.1). Sıra önemlidir: önce gönderilseydi Specta'nın eski değişikliği
   Azure'daki daha yeni değişikliğin üzerine yazardı (4.3).
4. `LastPulledAt` yalnızca bütün projeleri okuyan ve yarıda kalmayan bir turdan sonra ilerler. Tek projenin "Şimdi eşitle"si
   ve Azure'a ulaşılamadığı için yarıda kalan tur ilerletmez; sonraki tur aynı değişiklikleri yeniden okur.
5. Bir şirketin hatası diğerlerini durdurmaz; loga şirket kimliği ve hata yazılır (anahtar yazılmaz).

Bilinen sınır: proje bağlantısı kaldırılıp yeniden kurulursa, aradaki sürede Azure'da yapılan değişiklikler iş yeniden
değişene kadar çekilmez.

`AzureDevOps:Enabled` (varsayılan `true`) kapalıysa iş çalışmaz; testlerde kapalıdır, testler eşitlemeyi doğrudan çağırır.

### 5.3 Azure'dan gelen değişikliği kim yazmış görünür

Arka plan işinde giriş yapan kullanıcı yoktur; ama `AuditableEntityInterceptor` bir kullanıcı ister. İş, bağlantının
`ActorUserId`'si (bağlantıyı son kaydeden Şirket Yöneticisi) olarak çalışır: `IBackgroundUser.ActAs(userId, tenantId)`
(`Isdlc.Application/Common/Interfaces/`). API'de `CurrentUserService` hem `ICurrentUserService` hem `IBackgroundUser`'dır;
istekte JWT'yi okur (`HttpCurrentUserService`), arka planda `ActAs` ile verilen kullanıcıyı döner ve o sırada Şirket
Yöneticisi sayılmaz. Görevin geçmişinde değişikliği o kişi yapmış
görünür; değişiklik geçmişinde satırın yanına "Azure DevOps" işareti konur (denetim kaydına `Source` alanı eklenmez, ekran
bunu `AzureDevOpsWorkItemLink`'ten bilir — açık konu 2). `ActorUserId` pasif kullanıcıysa eşitleme durur ve bağlantı
"Bağlantıyı kuran kullanıcı pasif; bağlantıyı yeniden kaydedin." hatasını gösterir.

### 5.4 Hatalar

| Durum | Ne olur |
| --- | --- |
| Azure'a ulaşılamıyor, 429, 5xx, zaman aşımı (10 sn) | Yazma sırasında: satır `Pending` kalır, `Attempts` artar, sonraki turda yeniden denenir; 5 denemede `Failed`. Liste ya da okuma sırasında: tur durur, deneme sayılmaz |
| 401 / 403 (anahtar geçersiz, süresi dolmuş, izni yok) | Şirketin bütün eşitlemesi durur: bağlantının `LastError`'u "Erişim anahtarı geçersiz ya da süresi dolmuş." olur, anahtar yeniden kaydedilene kadar iş o şirketi atlar |
| 404 (Azure'daki iş silinmiş) | Satır `Failed`, "Azure'daki iş bulunamadı (silinmiş olabilir)." Görev yeniden gönderilebilir (yeni iş açılır) |
| 400 (iş türünde zorunlu alan, geçersiz durum) | Satır `Failed`, "Azure DevOps işi kabul etmedi: " + Azure'un mesajı (300 karakterde kesilir) |
| İş türü Azure projesinden silinmiş | Satır `Failed`, "Seçilen iş türü bu Azure DevOps projesinde yok." |
| Bağlantıyı kuran kullanıcı pasif | Bağlantının `LastError`'u "Bağlantıyı kuran kullanıcı pasif; bağlantıyı yeniden kaydedin."; eşitleme durur |
| Data Protection anahtarı kayıp (şifre çözülemiyor) | Bağlantı "Erişim anahtarı okunamadı; yeniden girin." Eşitleme durur |

`Failed` satır elle yeniden denenir (Bölüm 6.3). Görevi kaydetmek hiçbir hatada bozulmaz.

## 6. Uç noktalar

### 6.1 Şirketin bağlantısı (yalnızca Şirket Yöneticisi)

| İstek | Açıklama | Başarılı cevap |
| --- | --- | --- |
| `GET /integrations/azure-devops` | Bağlantı; yoksa `connected: false` | `200` `AzureDevOpsConnectionDto` |
| `PUT /integrations/azure-devops` | `{ organizationUrl, token?, isActive }`. `token` boşsa eskisi kalır (ilk kayıtta zorunlu). Kaydetmeden önce bağlantı denenir (`GET {org}/_apis/projects?$top=1`); başarısızsa kaydedilmez | `200` `AzureDevOpsConnectionDto` |

`AzureDevOpsConnectionDto`: `connected`, `organizationUrl`, `tokenHint`, `isActive`, `lastCheckedAt`, `lastError`,
`actor` (`{ id, fullName }`). **Anahtarın kendisi hiçbir cevapta dönmez.**

### 6.2 Projenin bağlantısı

| İstek | Kim | Açıklama | Başarılı cevap |
| --- | --- | --- | --- |
| `GET /integrations/azure-devops/projects` | Proje Yönetimi | Azure'daki projeler (`{ id, name }`), bağlama ekranının listesi | `200` |
| `GET /integrations/azure-devops/projects/{azureProjectId}/work-item-types` | Proje Yönetimi | İş türleri (`{ name, states: [{ name, category }], hasPriority }`) | `200` |
| `GET /projects/{projectId}/azure-devops` | Herkes | Projenin bağlantısı ve sayılar (`pending`, `synced`, `failed`); bağlı değilse `linked: false`; şirketin bağlantısı yoksa ya da kapalıysa `available: false`; eşitleme durduysa `connectionError` | `200` `AzureDevOpsProjectLinkDto` |
| `PUT /projects/{projectId}/azure-devops` | Proje Yönetimi | `{ azureProjectId, workItemType, areaPath?, sendExistingItems }`. `sendExistingItems: true` ise projenin iptal ve mükerrer olmayan, bağlantısı olmayan görevleri `Pending` olur. Proje kayıt almıyorsa 409; bağlıyken başka Azure projesi seçilirse 400 | `200` `AzureDevOpsProjectLinkDto` |
| `POST /projects/{projectId}/azure-devops/remove` | Proje Yönetimi | Bağlantıyı kaldır (`IsActive = false`); görevlerin bağlantıları `Paused` olur. Azure'daki işler silinmez | `204` |
| `GET /projects/{projectId}/azure-devops/work-items` | Herkes | Projenin görevlerinin Azure karşılıkları (`AzureDevOpsWorkItemLinkDto` listesi, 6.3) | `200` |
| `POST /projects/{projectId}/azure-devops/sync` | Herkes | Projeyi hemen eşitle (5.2'nin 2 ve 3. adımı, yalnızca bu proje): önce çeker, sonra gönderir. Eşitleme durmuşsa ve hiçbir şey yapılamadıysa 400 ve nedeni | `200` `{ pushed, pulled, failed }` |

Bağlı bir projenin iş türü değiştirilirse yalnızca yeni açılan işler yeni türde açılır. Başka bir Azure projesine geçmek için
önce bağlantı kaldırılır; eski görevler eski işlerine bağlı kalır (`Paused`).

### 6.3 Görev

| İstek | Kim | Açıklama | Başarılı cevap |
| --- | --- | --- | --- |
| `POST /projects/{projectId}/work-items/{id}/azure-devops` | Herkes | Görevi gönder: bağlantısı yoksa oluşturur, `Failed` ise `Attempts`'i sıfırlayıp `Pending` yapar. Proje bağlı değilse 400 | `200` `AzureDevOpsWorkItemLinkDto` |

`AzureDevOpsWorkItemLinkDto`: `{ workItemId, externalId, url, externalState, status, lastSyncedAt, lastError }`.
`WorkItemDto` ve `WorkItemListItemDto` **değişmez** (görev modülüne dokunulmaz); ekran görevlerin Azure bilgisini
`GET /projects/{projectId}/azure-devops/work-items`'tan alıp görev listesiyle birleştirir.

## 7. Yetkiler

| İş | Kim |
| --- | --- |
| Şirketin bağlantısını görmek, kurmak, anahtarı değiştirmek, kapatmak | Şirket Yöneticisi |
| Projeyi bağlamak, bağlantıyı kaldırmak, Azure proje ve iş türü listesini görmek | Proje Yönetimi |
| Görevin Azure bağlantısını görmek, görevi göndermek, "Şimdi eşitle" | Şirketteki herkes (görev düzenlemek gibi) |

Yetkiler `LoadAccessAsync` ile okunur, mesajlar `PermissionMessages`'tan gelir (AGENTS.md Bölüm 8). Yeni yetki eklenmez.

## 8. Erişim anahtarının saklanması

- **Repoya hiçbir anahtar girmez.** `appsettings*.json`'da da anahtar yoktur; anahtarı Şirket Yöneticisi ekrandan girer.
- **Şifreleme:** `ISecretProtector` (`Isdlc.Application/Common/Interfaces/`: `Protect(string)`, `TryUnprotect(string)`: çözülemezse `null`),
  uygulaması `DataProtectionSecretProtector` (`Isdlc.Infrastructure/Integrations/`), ASP.NET Core Data Protection ile, amaç
  adı `Isdlc.Integrations.AzureDevOps.Token`. Yeni paket gerekmez; Infrastructure projesine yalnızca
  `<FrameworkReference Include="Microsoft.AspNetCore.App" />` eklenir (framework'ün parçası).
- **Data Protection anahtarları:** `DataProtection:KeysPath` klasöründe (boşsa `App_Data/keys`, `.gitignore`'da). Bu klasör
  kaybolursa kayıtlı PAT'ler çözülemez ve yeniden girilmesi gerekir (5.4). Yayına çıkarken klasör kalıcı bir yere bağlanır.
- **API anahtarı hiç döndürmez;** yalnızca `tokenHint`. Anahtar loga, hata mesajına, denetim kaydına yazılmaz.
- **İstek dışarıya yalnızca Azure'a gider:** `organizationUrl` yalnızca `https://dev.azure.com/{org}` ya da
  `https://{org}.visualstudio.com` olabilir (`{org}`: harf, rakam, tire; 1–50 karakter). Başka bir adrese (iç ağdaki bir
  sunucu gibi) istek atılamaz. Yönlendirme (redirect) izlenmez.
- Anahtar Azure'a yalnızca `Authorization: Basic base64(":" + PAT)` başlığıyla gider; `api-version=7.1`.
- Kullanıcılara önerilen PAT: yalnızca **Work Items (Read & write)** ve **Project and Team (Read)** izinli, süresi en fazla
  1 yıl. Süresi dolunca 401 alınır (5.4) ve ekran yöneticiye yenilemesini söyler.

## 9. Şirket ayrımı

- Üç tablo da `ITenantOwned`; global filtre her yerde geçerli. `TenantId` `TenantInterceptor` ile dolar.
- Projeye bağlantı yazılırken proje ve şirketin bağlantısı filtreden geçerek okunur.
- Arka plan işi her şirketi ayrı kapsamda, `ITenantContext.Use` ile işler (multi-tenancy.md → 3, seed gibi);
  `IgnoreQueryFilters` yoktur. Bir şirketin anahtarı yalnızca o şirketin kapsamında çözülür.
- Azure'dan gelen sorumlu e-postası yalnızca o şirketin kullanıcılarında aranır.
- `ExternalId` benzersizliği şirkete göredir: iki şirket aynı Azure organizasyonunu bağlayabilir.

## 10. Ekranlar

- **Yönetim → Entegrasyonlar** (`/admin/integrations`, Şirket Yöneticisi; diğer yönetim sayfaları gibi): organizasyon adresi,
  erişim anahtarı (parola alanı; kayıtlıysa `…a1b2` gösterilir, boş bırakmak eskisini korur), "Eşitleme açık", eşitlemeyi
  yapan kişi, son başarılı bağlantı ve eşitleme durduysa nedeni. Gereken PAT izinleri ekranda yazar.
- **Proje → Görevler sekmesi:** listenin üstünde bir Azure DevOps şeridi (`app-azure-devops-project-bar`). Bağlı değilse
  Proje Yönetimi olana "Azure DevOps'a bağla" (pencere: Azure projesi, iş türü, alan, "Projedeki mevcut görevleri de
  gönder"); diğerleri şeridi görmez. Bağlıysa Azure projesi ve iş türü, `gönderilecek / hata` sayıları, "Şimdi eşitle"
  (kayıt almayan projede yok); Proje Yönetimi için "Değiştir" ve "Bağlantıyı kaldır".
- **Görev satırı (liste görünümü):** Azure numarası küçük bir rozet (`#1234`); hata varsa kırmızı, gönderilmeyi beklerken
  soluk. Panoda gösterilmez.
- **Görev detayı:** "Azure DevOps'ta aç (#1234)", eşitleme durumu, Azure'daki durum adı, son eşitleme, hata mesajı;
  `Failed` ise "Yeniden gönder", bağlantısı yoksa "Azure DevOps'a gönder".
- Bu üçü proje sayfasının sağladığı `AzureDevOpsProjectStore`'dan okur (bağlantı ve görevlerin Azure bilgisi bir kez
  yüklenir); gönderilmeyi bekleyen görev varken 30 saniyede bir yenilenir. Görev modülünün liste ve formuna yalnızca rozet ve
  panel yerleştirilir.
- Şirketin bağlantısı yoksa ya da kapalıysa bu öğelerin hiçbiri görünmez.

## 11. Hata mesajları

| Durum | Kod | Mesaj |
| --- | --- | --- |
| Adres biçimi yanlış | 400 | "Adres https://dev.azure.com/kurum ya da https://kurum.visualstudio.com biçiminde olmalı." (`errors.organizationUrl`) |
| İlk kayıtta anahtar yok | 400 | "Erişim anahtarı zorunludur." (`errors.token`) |
| Bağlantı denemesi başarısız (401/403) | 400 | "Azure DevOps bu anahtarı kabul etmedi; anahtarı ve izinlerini kontrol edin." (`errors.token`) |
| Organizasyon bulunamadı (404) | 400 | "Azure DevOps organizasyonu bulunamadı." (`errors.organizationUrl`) |
| Azure'a ulaşılamıyor | 503 | "Azure DevOps'a şu anda ulaşılamıyor." |
| Şirketin bağlantısı yok / kapalı | 400 | "Şirketin Azure DevOps bağlantısı kurulmamış." |
| Proje bağlı değil | 400 | "Proje bir Azure DevOps projesine bağlı değil." |
| İş türü Azure projesinde yok | 400 | "Seçilen iş türü bu Azure DevOps projesinde yok." (`errors.workItemType`) |
| Şirket Yöneticisi değil | 403 | "Bu işlem için şirket yöneticisi olmalısınız." |
| Proje Yönetimi yok | 403 | `PermissionMessages` ile, «Proje Yönetimi» |
| Proje kayıt almıyor | 409 | `ProjectAccess.NotWritableMessage` |
| Bağlıyken başka Azure projesi seçildi | 400 | "Başka bir Azure DevOps projesine geçmek için önce bağlantıyı kaldırın." |
| Azure projesi bulunamadı | 400 | "Azure DevOps projesi bulunamadı." (`errors.azureProjectId`) |
| Erişim anahtarı reddedildi (eşitlemede) | 400 / bağlantıda | "Erişim anahtarı geçersiz ya da süresi dolmuş." |
| Erişim anahtarı çözülemiyor | bağlantıda | "Erişim anahtarı okunamadı; yeniden girin." |

## 12. Testler

Testler **gerçek Azure'u çağırmaz**: `IAzureDevOpsClient` (`Isdlc.Application/Integrations/`) testlerde sahte bir
uygulamayla (`FakeAzureDevOpsClient`, bellekteki işler, revizyon ve hata üretme) verilir; CI'da ağ gerekmez.

- **Saf kurallar** (`AzureDevOpsSyncRules`, veritabanısız): durum eşlemesi iki yönde, bütün Specta durumları × bütün Azure
  kategorileri (iş türünde `Resolved` / `Removed` olan ve olmayan); "kategori aynıysa değişmez"; öncelik eşlemesi; çakışmada
  son değişenin seçilmesi; adres doğrulaması (geçerli iki biçim, `http://`, başka alan adı, `dev.azure.com.evil.com`, yol
  ekleri).
- **Servis testleri** (`[Collection("Database")]`): bağlantı kaydı anahtarı şifreli yazar ve cevapta döndürmez; boş `token`
  eskisini korur; bağlı projede görev açılınca `Pending` satır oluşur; gönderim iş açar ve numarayı yazar; Azure'dan gelen
  durum, başlık, sorumlu uygulanır; "Onay gerekir" ve bekleme kuralı Azure'dan gelen değişikliği durdurur ve mesaj yazar;
  kayıt almayan projede çekme yapılmaz; 401 şirketin eşitlemesini durdurur; 5 başarısız denemede `Failed`; yetkiler (Şirket
  Yöneticisi, Proje Yönetimi).
- **Dosyalar:** `Integrations/AzureDevOpsRulesTests`, `AzureDevOpsSyncRulesTests` (saf kurallar, JSON Patch, WIQL, Azure'un
  cevabını okuma), `AzureDevOpsConnectionServiceTests`, `AzureDevOpsSyncTests` (bağlama ve gönderme), `AzureDevOpsPullTests`
  (çekme, kurallar, çakışma, bildirimler); `Tenants/IntegrationIsolationTests`, `Tenants/AzureDevOpsLinkIsolationTests`.
  Her test kendi şirketini açar (`AzureDevOpsTestCompany`). Frontend: `features/integrations/` altındaki `*.spec.ts`.
- **Şirket ayrımı** (`Tenants/`): A'nın bağlantısı B'de görünmez; B, A'nın projesini bağlayamaz; arka plan işi A'yı işlerken
  B'nin görevine dokunmaz; Azure'dan gelen e-posta B'nin kullanıcısıyla eşleşmez.

## 13. İşler ve sıra

Her biri ayrı, küçük bir PR (PLANNING.md → Birlikte çalışma kuralları):

| İş | Kapsam |
| --- | --- |
| **I1** | Bu sözleşme; AGENTS.md'ye modül, alan sözlüğü ve Bölüm 8 notu; PLANNING.md Faz 9+ satırına bağlantı |
| **I2** | `AzureDevOpsConnection`, `ISecretProtector`, `IAzureDevOpsClient` + `HttpAzureDevOpsClient`, 6.1 uçları, saf kurallar ve testleri |
| **I3** | Proje bağlantısı (6.2), Specta → Azure gönderimi, arka plan işi (gönderme), görev ucu (6.3) |
| **I4** | Azure → Specta çekme (4.1–4.3, 5.2 adım 3), şirket ayrımı testleri |
| **I5** | Ekranlar (Bölüm 10) |

Çapraz test kuralı gereği (Erva → Baran'ın modülleri), I4'ün şirket ayrımı testlerini Erva'nın yazması önerilir.

## 14. AGENTS.md'ye eklenecekler (I1)

- **Bölüm 3:** modül tablosuna `Integrations` ("Azure DevOps bağlantısı: görevlerin Azure Boards ile iki yönlü eşitlenmesi").
- **Bölüm 6:** `AzureDevOpsConnection`, `AzureDevOpsProjectLink`, `AzureDevOpsWorkItemLink`, `AzureDevOpsSyncStatus`, `ISecretProtector`.
- **Bölüm 8:** "Dış sistem anahtarları (PAT) yalnızca ekrandan girilir, `ISecretProtector` ile şifreli saklanır ve hiçbir
  cevapta dönmez; Data Protection anahtarları `DataProtection:KeysPath`'te, git dışında."

## 15. Açık konular

1. ~~**Onay**~~ Kapandı (9 Aralık 2026): Baran onayladı; ekip (Erva, Dide) PR'da bilgilendirilir.
2. **Değişikliği kim yaptı:** Azure'dan gelen değişiklik geçmişte bağlantıyı kuran yöneticinin adıyla görünür (5.3).
   Gerekirse denetim kaydına bir `Source` alanı eklenir; şimdilik yok.
3. **Birden fazla sorumlu:** Azure'da iş tek kişiye atanır; Specta'da ilk sorumlu gönderilir (Bölüm 4).
4. **Webhook:** Kurulum internete açılınca Azure service hook ile anlık eşitleme eklenebilir; çekme yedek olarak kalır.
5. **İsteğin sahibi ve amacı:** İsteyen kişiyle kapsam (Bölüm 1) teyit edilecek.
6. **Varsayılan öncelik:** Agile sürecinde yeni işler Azure'da öncelik 2 ile açılır. Önceliği "Yok" olan görev, Azure'daki
   işi bir sonraki değişişinde Specta'da "Yüksek" olur (Specta "öncelik yok" gönderemez).
7. **Kullanılmayan kolon:** `AzureDevOpsProjectLink.LastSyncedAt` hiç yazılmıyor; bir sonraki migration'la kaldırılabilir.
8. **Gerçek Azure ile deneme:** Testler sahte Azure'la çalışır; bağlı projenin ekranları ve uçtan uca eşitleme gerçek bir
   Azure DevOps organizasyonuyla bir kez denenmeli.

## 16. Uygulamada sözleşmeden ayrılan yerler

İlk onaylanan metne göre değişenler (ayrıntısı yukarıdaki bölümlerde):

| Konu | İlk metin | Uygulama | Neden |
| --- | --- | --- | --- |
| Gönderilecek işareti (3) | `Status`, `NeedsPush` kolonları | `ChangeCount`, `PushedChangeCount`, `IsFailed`; durum hesaplanır | Gönderim sırasında yapılan değişiklik kaybolmaz |
| Değişikliğin yakalanması (5.1) | `WorkItemService` içinde | EF interceptor | Görev modülüne dokunulmaz |
| Görevin Azure bilgisi (6.3) | `WorkItemDto`'ya `azureDevOps` | Ayrı uç `GET …/azure-devops/work-items` | Görev modülüne dokunulmaz |
| Açıklamadaki Specta bağlantısı (5.1) | Eklenir | Yalnızca `Specta` etiketi | Uygulamanın adres ayarı yok |
| Tur sırası (5.2) | Gönder, sonra çek | Çek, sonra gönder | Son değişen kazansın (4.3) |
| Çekme sorgusu (5.2) | `Specta` etiketiyle, `LastSyncedAt`'tan | Etiketsiz, bağlantının `LastPulledAt`'ından | Etiketi silinen iş de çekilsin; proje bağlantısı denetlenen bir kayıt |
| Geri gönderilmeme | — | Aynı kayıtta `ExternalRevision` yazılıyorsa sayılmaz | Ek kolon gerekmez |
| Çakışma (4.3, 5.4) | `test /rev`, 412'de önce çek | Zaman karşılaştırması, `412` yok | Çekme zaten gönderimden önce |
| Arka plandaki kullanıcı (5.3) | — | `IBackgroundUser`, `CurrentUserService` | Interceptor'lar kullanıcı ister |
| "Şimdi eşitle" (6.2) | En fazla 30 saniye bekler | Süre sınırı yok; her Azure çağrısı 10 saniye | — |
| Ekran yolu (10) | `/settings/integrations` | `/admin/integrations` | Diğer yönetim sayfalarıyla aynı yer |
| Görevler sekmesi (10) | Başlıkta düğme | Listenin üstünde şerit | Görev listesine dokunulmaz |

Yeni ayarlar: `AzureDevOps:Enabled` (varsayılan `true`), `AzureDevOps:SyncIntervalSeconds` (varsayılan 60, en az 10),
`DataProtection:KeysPath`. Migration'lar: `AddAzureDevOpsConnections` (I2), `AddAzureDevOpsLinks` (I3), `AddAzureDevOpsPull` (I4).
