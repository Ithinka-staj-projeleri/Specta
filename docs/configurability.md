# Şirkete Göre Ayarlanabilirlik — Sözleşme

Faz 7'nin uygulama ayrıntıları. Bu belgede şunlar yazılıdır: veri modeli, bugünkü verinin taşınması, kurallar, uç noktalar,
hata mesajları ve testler. Konular: yetkiler, şirkete özel alanlar, yapay zekâ modeli ve kullanımı. Plan, kararlar ve iş dağılımı: [phase-7-plan.md](phase-7-plan.md).
Durum: **onaylandı** (26 Kasım 2026, #178). Sorumlu: Erva (A1). Uygulama: A2–A9.
A2 (yetkiler, backend), A4 (adım ön koşulları), A5 (atlama kuralları), A6 (şirkete özel alanlar) ve A9 (yapay zekâ modeli ve kullanımı) uygulandı.

**Faz 8 · B8 ile akış kalktı:** Bölüm 4 (adım ön koşulları), 5 (atlama kuralları) ve 7 (akış düzenleme) kaldırıldı;
bölüm numaraları koddaki göndermeler için korundu. Projedeki iş artık görevlerle izlenir ([work-items.md](work-items.md)).
Faz 8 · B9 ile yetkiler üçe indi (Talep Açma, Proje Yönetimi, Onay; ilki 9 Aralık 2026'ya kadar "Analiz" adını taşıyordu); geçerli kurallar Bölüm 2'nin başındadır, altındaki A2 anlatımı tarihçedir.

Kurallar uygulandıkça AGENTS.md'ye taşınır (Bölüm 10). Bölüm numaraları plandaki kararlara göndermede kullanılır:
"karar 8", plan Bölüm 3'teki 8 numaralı karardır.

## 1. Kavramlar

| Türkçe | Kodda | Açıklama |
| --- | --- | --- |
| Yetki | `Permission` (enum) | Yalnızca birkaç işi açan, platformda sabit üç değer; her şirkette aynı (Bölüm 2). Faz 7'de altıydı |
| Kullanıcının yetkileri | `UserPermission` | Kullanıcı başına sıfır ya da daha fazla yetki |
| Platform Yöneticisi | `User.IsPlatformAdmin` | Faz 6'daki `UserRole.PlatformAdmin`'in yerini alır; şirketi ve yetkisi yoktur |
| Şirket Yöneticisi | `User.IsTenantAdmin` | Faz 6'daki gibi bir işarettir; Faz 8'den beri bütün yetkilere sahiptir (`PermissionRules.Effective`) |
| Şirkete özel alan | `CustomField`, `Project.CustomValues` | Talep Kayıt Formu'na şirketin eklediği alan ve projedeki değeri (Bölüm 6) |
| Yapay zekâ kullanımı | `AiUsage` | Yapay zekâ servisine yapılan her çağrının kaydı (Bölüm 8) |

## 2. Yetkiler (A2, A3; Faz 8 · B9)

### Faz 8 · B9'dan sonra (geçerli)

Akış kalkınca (B8) altı yetkiden üçü kaldı. Satış, Geliştirme ve Test yalnızca akış adımları içindi; o işler artık görevlerde
yapılır ve görevler herkese açıktır, bu yüzden bu yetkiler kalktı (karar 18; ekip içi ayrım etiketle yapılır).

| Değer | Ekranda | Neyi açar |
| --- | --- | --- |
| `Analysis` | Talep Açma | Talep açmak (şablondan ve e-postadan taslakla da) |
| `ProjectManagement` | Proje Yönetimi | Aşama eklemek, düzenlemek, sıralamak, pasife almak; görevler arasında bekleme bağlantısı kurmak ve kaldırmak; projeyi Tamamlandı'ya almak ve oradan çıkarmak |
| `Approval` | Onay | Talebi reddetmek, ertelemek, değerlendirmeye geri almak; "Onay gerekir" işaretli görevi Tamamlandı'ya almak; işareti koymak ve kaldırmak |

- Bunların dışındaki her iş şirketteki herkese açıktır: görev eklemek, düzenlemek, sorumlu ve etiket vermek, durumu
  değiştirmek, belge eklemek; risk, açık konu, tutanak, gereksinim, formlar, panel, arama, yapay zekâ yardımcıları
  (tam tablo: [work-items.md](work-items.md) → Kim ne yapabilir).
- **Taşıma:** migration `RemoveSalesDevelopmentTestingPermissions` bütün şirketlerde `Sales`, `Development` ve `Testing`
  satırlarını `UserPermissions`'tan siler; kullanıcılar kalır, o yetkileri olan kişi yetkisiz kalır. Geri alınmaz. Ithinka'nın
  seed kullanıcılarından Can Öztürk, Zeynep Arslan, Burak Şahin ve Selin Koç yetkisizdir.
- **Ekran adları** `PermissionNames.ToDisplayName()`: "Analiz adımları", "Proje yönetimi adımları", "Onay ve karar" yerine
  **Talep Açma**, **Proje Yönetimi**, **Onay** (work-items.md → Açık konular 3; "Analiz" 9 Aralık 2026'da "Talep Açma" oldu,
  çünkü yetki yalnızca talep açmayı sağlar). Frontend'de `shared/models/permission.ts`.
- **Mesajlar** (`PermissionMessages`): adımdan söz eden `ForStep`, `ForApproval`, `ForDecision` kalktı. Geçerli olanlar:

| Durum | Mesaj |
| --- | --- |
| Talep açmak | "Talep açmak için «Talep Açma» yetkisi gerekir. Şirket yöneticinizden isteyin: {yöneticiler}." |
| "Onay gerekir" işaretli görevi tamamlamak | "Bu görevi tamamlamak için «Onay» yetkisi gerekir. …" |
| Onay işaretini değiştirmek | "«Onay gerekir» işaretini değiştirmek için «Onay» yetkisi gerekir. …" |
| Bekleme bağlantısı | "Görevler arasında bekleme bağlantısı kurmak ya da kaldırmak için «Proje Yönetimi» yetkisi gerekir. …" |
| Aşama | "Aşama eklemek ve düzenlemek için «Proje Yönetimi» yetkisi gerekir. …" |
| Proje durumu | "Projeyi «{eski}» durumundan «{yeni}» durumuna almak için «{yetki}» yetkisi gerekir. …" |
| Analist / yönetici olarak seçilen kişide yetki yok | `400` "Seçilen kişinin «Analiz» yetkisi yok." / "Seçilen kişinin «Proje Yönetimi» yetkisi yok." |

- **Rol ve hazır set yok.** Faz 8'de B9'dan sonra unvan setleri (İş Analisti, Proje Yöneticisi…) de kaldırıldı:
  Şirket Yöneticisi her yetkiyi kutusundan tek tek verir; `GET /permissions` yalnızca `permissions` döner.

### Faz 7 · A2'deki hali (tarihçe)

Aşağıdaki alt bölümler A2'nin uyguladığı altı yetkili düzeni anlatır; veri modeli, `GET /users/me`, `GET /permissions` ve
"yetkiler token'a yazılmaz" kuralı aynen geçerlidir, adım ve akıştan söz eden satırlar B8 ve B9 ile geçersizdir.

### Yetki listesi

| Değer | Ekranda | Neyi açar |
| --- | --- | --- |
| `Analysis` | Analiz adımları | Sorumlusu bu yetki olan adımlar; **talep açma** (yeni talep akışın ilk adımıdır); projenin iş analisti seçilebilme; e-postadan talep taslağı |
| `ProjectManagement` | Proje yönetimi adımları | Sorumlusu bu yetki olan adımlar; projenin proje yöneticisi seçilebilme |
| `Approval` | Onay ve karar | Onaylayanı bu yetki olan adımlar; talebi reddetme, erteleme, değerlendirmeye geri alma |
| `Sales` | Teklif ve anlaşma | Sorumlusu bu yetki olan adımlar |
| `Development` | Geliştirme | Sorumlusu bu yetki olan adımlar |
| `Testing` | Test | Sorumlusu bu yetki olan adımlar |

- Enum veritabanında metin olarak tutulur (AGENTS.md Bölüm 8). Ekrandaki adlar tek yerde: `PermissionNames.ToDisplayName()`
  (bugünkü `UserRoleNames`'in yerini alır). Frontend'de karşılığı `shared/models/permission.ts`.
- **Akış dışındaki işler yetki istemez** (karar 2a). Şirketin her aktif kullanıcısı risk, açık konu, tutanak, gereksinim,
  doküman, soru formları, panel, arama ve yapay zekâ yardımcılarını (e-postadan taslak hariç) kullanır.
  Bunlarda bugün unvana bakan bir kural varsa kaldırılır.

### Veri modeli

**`User`** (değişen alanlar)

| Alan | Tür | Kural |
| --- | --- | --- |
| `Role` | — | **Kaldırılır** |
| `IsPlatformAdmin` | bool | Yeni. Varsayılan `false` |
| `IsTenantAdmin` | bool | Değişmez |
| `Permissions` | `ICollection<UserPermission>` | Yeni |

Kısıt (bugünkü `CK_Users_TenantByRole`'ün yerini alır):
`CHECK ((IsPlatformAdmin = 1 AND TenantId IS NULL AND IsTenantAdmin = 0) OR (IsPlatformAdmin = 0 AND TenantId IS NOT NULL))`.
Platform Yöneticisinin yetkisi olamaz (interceptor reddeder, 500 ve log; Faz 6'daki gibi).

**`UserPermission`** — kullanıcının yetkisi (yeni tablo `UserPermissions`)

| Alan | Tür | Kural |
| --- | --- | --- |
| `Id` | int | |
| `TenantId` | int | `ITenantOwned`; kullanıcının şirketi |
| `UserId` | int (FK → User) | |
| `Permission` | `Permission` | Benzersiz: `(UserId, Permission)` |

Denetim kaydına yazılmaz (`User` gibi).

**`ProcessStep`** (değişen alanlar)

| Alan | Tür | Kural |
| --- | --- | --- |
| `ResponsibleRole` | — | **Kaldırılır** → `ResponsiblePermission` (`Permission`, zorunlu) |
| `ApproverRole` | — | **Kaldırılır** → `ApproverPermission` (`Permission?`, yalnızca onay adımında) |

Seed dosyalarında `responsibleRole` / `approverRole` alanları `responsiblePermission` / `approverPermission` olur.

### Bugünkü verinin taşınması (tek migration, A2)

| Bugün | Sonra |
| --- | --- |
| `Role = BusinessAnalyst` | `Analysis` |
| `Role = SoftwareDepartmentManager` | `Approval` |
| `Role = ProjectManager` | `ProjectManagement` |
| `Role = SalesRepresentative` | `Sales` |
| `Role = SoftwareDeveloper` | `Development` |
| `Role = TestSpecialist` | `Testing` |
| `Role = PlatformAdmin` | `IsPlatformAdmin = 1`, yetki yok |
| Adımın `ResponsibleRole` / `ApproverRole` | Aynı tabloyla `ResponsiblePermission` / `ApproverPermission` |

Migration bitince her kullanıcının ve her adımın eski rolüne karşılık gelen yetkiyi taşıdığı bir testle doğrulanır.

### Kim ne yapabilir

| Kural | Bugün | Sonra |
| --- | --- | --- |
| Adımda işlem | `ProcessProgress.CanActOnStep`: kullanıcının unvanı = adımın onaylayanı ya da sorumlusu | Kullanıcının yetkileri arasında `ApproverPermission ?? ResponsiblePermission` var |
| Talep açma | İş Analisti | `Analysis` |
| E-postadan talep taslağı | İş Analisti | `Analysis` |
| Projenin iş analisti | İş Analisti unvanlı aktif kullanıcı | `Analysis` yetkili aktif kullanıcı |
| Projenin proje yöneticisi | Proje Yöneticisi unvanlı aktif kullanıcı | `ProjectManagement` yetkili aktif kullanıcı |
| Reddet / ertele / geri al | Yazılım Departman Yöneticisi | `Approval` |
| Ekip iş yükünde bekleyen adım | Unvan eşleşir; İş Analisti ve Proje Yöneticisi adımları projeye atanan kişiye (atanmamışsa herkese) düşer | Yetki eşleşir; `Analysis` ve `ProjectManagement` adımları aynı kuralla projenin analistine ve yöneticisine düşer |
| Panelde "Bana bekleyen adımlar" (`DashboardService`) | Adımın unvanı kullanıcının unvanı; İş Analisti ve Proje Yöneticisi adımlarında yalnızca atandığı (ya da atanmamış) projeler | Adımın yetkisi kullanıcının yetkilerinden biri; aynı atama kuralı. Birden fazla yetkisi olanın listesi birleşimdir |
| Kullanıcılar ekranı, şirket ayarları, akış düzenleme, özel alanlar | Şirket Yöneticisi | Değişmez (`IsTenantAdmin`) |
| Şirketler | Platform Yöneticisi | `IsPlatformAdmin` |

Bugünkü gibi adımda işlemi projeye atanan kişiyle sınırlamayız; aynı yetkiye sahip herkes işlem yapabilir.
Atama yalnızca ekip iş yükü ve "Bana bekleyen adımlar" içindir.

### Giriş ve istek

- JWT'deki `role` claim'i kalkar; `platformAdmin` (`"true"` / `"false"`) eklenir. `tenant`, `mustChangePassword`
  değişmez. `tenantAdmin` claim'i sonradan kalktı: Şirket Yöneticisi işareti de veritabanından okunur
  ([multi-tenancy.md](multi-tenancy.md) → İstek başına).
- Yetkiler **token'a yazılmaz.** Şirket yöneticisi yetkiyi değiştirince bir sonraki istekte geçerli olsun diye servis gerekince
  veritabanından okur. *Uygulandı (A2):* `ICurrentUserService`'e metot eklenmedi; servisler `IApplicationDbContext` üzerindeki
  `LoadAccessAsync(userId)` (yetkiler ve şirket yöneticilerinin adları, `UserAccess`) ve `IsActiveUserWithAsync(userId, yetki)` ile
  okur (`Isdlc.Application/Identity/UserAccess.cs`). Şirket filtresinden geçtikleri için başka şirketin kullanıcısı bulunmaz;
  testlerde `TestUser` değişmeden çalışır. Süreç servisi kullanıcıyı zaten her komutta okuyordu, ayrıca önbellek gerekmedi.
- Giriş cevabının `user` nesnesinde `role` yerine `permissions: ["Analysis", …]` ve `isPlatformAdmin` döner.
- Frontend oturumdaki yetkileri `GET /api/v1/users/me` ile tazeler: sayfa açılınca ve 403 alınca.
  Cevap: `{ id, fullName, email, tenant, isTenantAdmin, isPlatformAdmin, permissions }`.

### Yetkisi olmayan kullanıcı (karar 2b)

Düğmeler gizlenmez; işlem yapılamıyorsa gerekçe yazar. Backend aynı metinle `403` döner.

| Durum | Mesaj |
| --- | --- |
| Adımı yapmak | "Bu adım için «{yetki}» yetkisi gerekir. Şirket yöneticinizden isteyin: {yöneticiler}." |
| Onay adımı | "Bu adımı onaylamak için «Onay ve karar» yetkisi gerekir. Şirket yöneticinizden isteyin: {yöneticiler}." |
| Reddetmek, ertelemek, geri almak | "Talep hakkında karar vermek için «Onay ve karar» yetkisi gerekir. Şirket yöneticinizden isteyin: {yöneticiler}." |
| Talep açmak | "Talep açmak için «Analiz adımları» yetkisi gerekir. Şirket yöneticinizden isteyin: {yöneticiler}." |
| Analist / yönetici olarak seçilen kişide yetki yok | `400` "Seçilen kişinin «Analiz adımları» yetkisi yok." / "Seçilen kişinin «Proje yönetimi adımları» yetkisi yok." |

- `{yöneticiler}`: şirketin aktif Şirket Yöneticilerinin adları, ada göre, virgülle. Hiç yoksa cümle "… Şirket yöneticinizden
  isteyin." diye biter.
- `AvailableActionsDto` (`GET /projects/{id}/process`) `BlockedReason`'ı bu metinle doldurur. Ayrıca yeni bir alan döner:
  `MissingPermission` (`Permission?`). Ekran bu alana bakarak yetki adını vurgular.
- "Yeni talep" düğmesi yetkisi olmayana da görünür; tıklayınca form yerine bu mesaj çıkar. Mesajın kaynağı `GET /users/me`
  ve `GET /api/v1/tenants/current` (yanına `admins: ["Deniz Aydın"]` eklenir).

### Hazır yetki setleri

Bu setler kaydedilmez; yalnızca formdaki kutucukları doldurur. `GET /api/v1/permissions` hem yetki listesini hem setleri döner,
böylece ekranda sabit liste kalmaz:

```jsonc
{
  "permissions": [ { "value": "Analysis", "name": "Analiz adımları" }, … ],
  "presets": [
    { "name": "İş Analisti", "permissions": ["Analysis"] },
    { "name": "Yazılım Departman Yöneticisi", "permissions": ["Approval"] },
    { "name": "Proje Yöneticisi", "permissions": ["ProjectManagement"] },
    { "name": "Satış Temsilcisi", "permissions": ["Sales"] },
    { "name": "Yazılım Geliştirici", "permissions": ["Development"] },
    { "name": "Test Uzmanı", "permissions": ["Testing"] }
  ]
}
```

### A2'de netleşenler

Sözleşmede yazmayan ama unvan kullanan yerler; A2 böyle uyguladı:

| Yer | Bugün | Sonra |
| --- | --- | --- |
| Onay bildirimi ("… onayınızı bekliyor") | `NotifyRoleAsync(unvan)` | `INotificationService.NotifyPermissionAsync(yetki)`: adımın onaylayan yetkisine sahip aktif kullanıcılar |
| `Seed/users.json` | `"role": "BusinessAnalyst"` | `"permissions": ["Analysis"]` (eşleme tablosu) |
| `GET /users` cevabı (`UserLookupDto`) | `role` | `permissions: Permission[]` |
| `TenantInterceptor`, `PlatformAdminSeeder` | `Role == PlatformAdmin` | `IsPlatformAdmin` |
| Ertelenmiş talepte yetkisiz kişiye mesaj | "… Yazılım Departman Yöneticisi değerlendirmeye geri alınca devam eder." | "Talep ertelendi; «Onay ve karar» yetkisi olan biri değerlendirmeye geri alınca devam eder." (`MissingPermission = Approval`) |
| Analist / yönetici seçimi, kişi pasif | "… aktif bir İş Analisti değil." | Yetkisi olmayanla aynı: "Seçilen kişinin «…» yetkisi yok." |
| Yetki alma | — | Kaldırılan yetkinin `UserPermissions` satırı silinir: kayıt değil ayardır, geçmiş ona bağlı değildir |
| `PUT /users/{id}` içinde `permissions` yok | — | Yetkiler değişmez (`null`); boş liste (`[]`) hepsini kaldırır. Yetki kutucukları olmayan eski form yetkileri silmesin diye |
| JWT | `role` | `platformAdmin`. Eski `role`'lü token'la Platform Yöneticisi yeniden giriş yapana kadar yönetici sayılmaz |

### Uç noktalar (değişenler)

| İstek | Değişiklik |
| --- | --- |
| `POST /tenants` | `admin` nesnesinden `role` kalkar: `{ fullName, email, temporaryPassword }`. Yönetici bütün yetkilere sahiptir (aşağıda) |
| `GET /users/manage` · `POST /users` · `PUT /users/{id}` | `role` yerine `permissions: Permission[]` (boş olabilir). `PlatformAdmin` verilemez; bilinmeyen değer `400` |
| `GET /users?role=` | `GET /users?permission=` olur (form seçicileri: analist `Analysis`, yönetici `ProjectManagement`) |
| `GET /users/me` | Yeni (yukarıda) |
| `GET /permissions` | Yeni (yukarıda); giriş yapmış herkes |
| `GET /tenants/current` | `admins` eklenir |

**Şirket Yöneticisi bütün yetkilere sahiptir** (Faz 8; önceden kendine yetki vermesi gerekiyordu ve yeni şirketin ilk
yöneticisi talep açamadan başlıyordu). Kural tek yerde: `PermissionRules.Effective(isTenantAdmin, kutular)`.
- `LoadAccessAsync` ve `IsActiveUserWithAsync` yöneticiyi her yetkiyle sayar.
- `GET /users/me`, `GET /users?permission=`, profil ve iş yükü yöneticinin yetkilerini üçü birden döner; yetki bildirimleri
  (`NotifyPermissionAsync`) yöneticilere de gider.
- `GET /users/manage` kutuları kaydedildiği gibi döner: işaret kaldırılınca onlar geçerli olur. Formda yöneticinin kutuları
  işaretli ve kilitlidir; listede "Tüm yetkiler" yazar.

Son aktif yöneticiyi kaldırma kuralı Faz 6'daki gibi kalır.

## 3. Ekranlar (A3)

Uygulandı. Yetki adları ve yardımcılar `shared/models/permission.ts`'te; `user-role.ts` ve `role.guard.ts` kaldırıldı. Oturum,
sayfa açılınca (`LayoutComponent`) ve her 403'te (`errorInterceptor`) `GET /users/me` ile tazelenir (`AuthService.refreshMe`);
Şirket Yöneticisi kendi yetkisini değiştirince form da tazeler. "Yeni talep" herkese görünür; yetkisi olmayanda talep formunun
yerine mesaj çıkar (`newRequestBlockedMessage`, şirket yöneticileri `GET /tenants/current`'ten).

| Ekran | Değişiklik |
| --- | --- |
| Platform → Yeni şirket | "Rol" alanı kalkar |
| Yönetim → Kullanıcılar | Liste: "Rol" sütunu yerine "Yetkiler" (adlar virgülle; yoksa "Yetki yok"). Form: "Rol" yerine yetki kutucukları (Faz 8'de "Hazır set" seçimi kaldırıldı; kutular tek tek işaretlenir) |
| Üst bar | "Elif Yılmaz · İş Analisti" yerine "Elif Yılmaz" ve şirket adı |
| Talepler → "+ Yeni talep" | Yetkisi olmayan için mesaj (Bölüm 2) |
| Proje formu | Analist ve yönetici seçicileri `GET /users?permission=` ile dolar |
| Kişi profili, ekip iş yükü | Unvan yerine yetkiler (ad virgülle) |
| `role.guard.ts`, `user-role.ts` | Kaldırılır. Rota korumaları: `tenantAdminGuard`, `platformAdminGuard` kalır; iş rotaları korumasız açılır, işlem düğmede kontrol edilir |

## 4. Adım ön koşulları (A4) — kaldırıldı

Faz 8 · B8'de akışla birlikte kalktı.

## 5. Atlama kuralları (A5) — kaldırıldı

Faz 8 · B8'de akışla birlikte kalktı.

## 6. Şirkete özel alanlar (A6)

### `CustomField` — şirketin alan tanımı (yeni tablo `CustomFields`)

| Alan | Tür | Kural |
| --- | --- | --- |
| `Id` | int | |
| `TenantId` | int | `ITenantOwned` |
| `Key` | string | Küçük harf, rakam ve tire, 2–50 (`butce-onayli`). Şirket içinde benzersiz; **değişmez** |
| `Label` | string | 1–100 |
| `Type` | `CustomFieldType` | `Text`, `Number`, `Date`, `Select`, `Boolean`; **değişmez** |
| `Options` | string[] (JSON) | Yalnızca `Select`'te; 1–50 seçenek, her biri 1–100. Seçenek eklenebilir; atlama kuralında kullanılan seçenek çıkarılamaz |
| `IsRequired` | bool | Zorunluysa talep kaydedilirken ve `RequestFormComplete` ön koşulunda aranır |
| `HelpText` | string? | En fazla 300 |
| `Order` | int | Formdaki sıra |
| `IsActive` | bool | Alan silinmez, pasife alınır. Pasif alan formda görünmez; değeri projede saklı kalır |

`AuditableEntity`'den türer.

### `Project.CustomValues`

- `nvarchar(max)` JSON nesnesi: `{ "butce-onayli": true, "sozlesme-no": "S-2026-14" }`.
- Değerin türü alanın türüne göre: metin (en fazla 500), sayı, tarih (`yyyy-MM-dd`), seçim (seçeneklerden biri), evet-hayır.
- Projenin denetim kaydına tek alan olarak yazılır (`CustomValues`, eski ve yeni JSON).

### Uç noktalar

| İstek | Kim | Cevap |
| --- | --- | --- |
| `GET /custom-fields` | Herkes (aktifler); `?includeInactive=true` yalnızca Şirket Yöneticisi | `200` `CustomFieldDto[]`, `Order`'a göre |
| `POST /custom-fields` | Şirket Yöneticisi | `201` `CustomFieldDto` |
| `PUT /custom-fields/{id}` | Şirket Yöneticisi | `200`. `Key` ve `Type` gönderilmez |
| `POST /projects` · `PUT /projects/{id}` | Bugünkü gibi | `customValues` nesnesi eklenir. Zorunlu ve aktif bir alan boşsa `400`, anahtar `customValues.{key}` ("Bu alan zorunludur.") |
| `GET /projects/{id}` | Bugünkü gibi | `customValues` eklenir |

Ekran: talep formunda ve Genel Bilgiler'de "Şirkete özel bilgiler" bölümü (alan yoksa görünmez). Yönetim → Talep alanları:
liste, ekle, düzenle, pasife al.

## 7. Akış düzenleme (A7, A8) — kaldırıldı

Faz 8 · B8'de akışla birlikte kalktı; yerine projede aşama ve görevler, şirkette proje şablonları var ([work-items.md](work-items.md)).

## 8. Yapay zekâ modeli ve kullanımı (A9)

### Veri

| Alan | Kural |
| --- | --- |
| `Tenant.AiModel` | string?, en fazla 100. Boşsa servisin varsayılanı |
| `Tenant.AiMonthlyTokenLimit` | int?; boşsa sınırsız (açık konu 6) |

**`AiUsage`** — her yapay zekâ çağrısı (yeni tablo `AiUsages`, `ITenantOwned`, denetim kaydına yazılmaz)

| Alan | Tür | Kural |
| --- | --- | --- |
| `Id` | long | |
| `TenantId` | int | |
| `UserId` | int (FK → User) | |
| `ProjectId` | int? (FK → Project) | E-postadan taslakta boş |
| `Assistant` | `AiAssistant` | `MeetingSuggestions`, `RiskSuggestions`, `RiskAssessment`, `RequestDraft`, `Transcription` |
| `Model` | string | Cevap veren model (yedek model devreye girdiyse o) |
| `InputTokens`, `OutputTokens` | int? | Ses kaydında boş |
| `AudioSeconds` | int? | Yalnızca ses kaydında |
| `DurationMs` | int | |
| `Succeeded` | bool | Başarısız çağrı da yazılır |
| `CreatedAt` | DateTime (UTC) | |

### Servis (`ai/`)

- Her isteğe isteğe bağlı `model` alanı eklenir. Servis önce bu modeli, sonra kendi yedek modellerini dener. Servis durumsuz kalır.
- Her cevaba `usage` eklenir: `{ "model": "...", "inputTokens": 812, "outputTokens": 240 }`. Ses kaydında
  `{ "model": "small", "audioSeconds": 61 }`. Bilgi bugün `llm.py`'de toplanıyor; yalnızca cevaba taşınır.
- `GET /v1/models`: servisin kullanabileceği metin modelleri (`list_text_models`).

### Kurallar ve uç noktalar

- Backend her çağrıda şirketin modelini gönderir ve kullanımı yazar. Kayıt asıl işlemi bozmaz; yazılamazsa loglanır.
- Sınır doluysa servis çağrılmadan `503` "Şirketinizin bu ayki yapay zekâ kullanım sınırı doldu." Ay, UTC takvim ayıdır;
  sayılan değer girdi + çıktı token'larıdır.
- `GET /agents/models` (Şirket Yöneticisi): servisten gelen model listesi. Servis kapalıysa boş liste.
- `GET` / `PUT /tenants/current/settings`: `aiModel` ve `aiMonthlyTokenLimit` eklenir. Listede olmayan model `400`
  "Seçilen model kullanılamıyor."
- `GET /tenants/current/ai-usage?month=2026-11` (Şirket Yöneticisi):
  `{ month, requests, inputTokens, outputTokens, audioSeconds, limit, byAssistant: [{ assistant, requests, tokens }] }`.
- Ekran: Şirket Ayarları'na "Model" seçimi, "Aylık sınır (token)" ve "Bu ayın kullanımı" kartı eklenir.

## 9. Hata mesajları (yeni)

Akışa ait mesajlar Faz 8 · B8'de kalktı; yetki mesajlarını B9 günceller.

| Durum | Kod | `detail` |
| --- | --- | --- |
| Talep açmak için yetki yok | `403` | "Talep açmak için «Analiz adımları» yetkisi gerekir. …" |
| Seçilen kişide yetki yok | `400` | "Seçilen kişinin «{yetki}» yetkisi yok." |
| Özel alan anahtarı kullanılıyor | `409` | "Bu anahtarla bir alan zaten var." |
| Özel alan anahtarı biçimi | `400` | "Anahtar küçük harf, rakam ve tireden oluşmalıdır (2–50 karakter)." |
| Model kullanılamıyor | `400` | "Seçilen model kullanılamıyor." |
| Aylık sınır doldu | `503` | "Şirketinizin bu ayki yapay zekâ kullanım sınırı doldu." |

## 10. AGENTS.md'ye taşınacaklar

Her iş kendi PR'ında taşır:
- **A2:** Bölüm 6'da `UserRole` satırları yerine `Permission`, `UserPermission`, `IsPlatformAdmin`. Bölüm 8'de "Giriş yapan
  kullanıcı" ve `HasPermissionAsync`. "Akış dışındaki işler yetki istemez" kuralı.
- ~~**A4:** Bölüm 6'da ön koşul; Bölüm 9'da `TestProjects.SatisfyAsync`.~~ Faz 8 · B8'de kalktı.
- ~~**A5:** Bölüm 6'daki "Atlanan adım" satırı `Conditions` ile değişir.~~ Faz 8 · B8'de kalktı.
- **A6:** Bölüm 6'da `CustomField`, `CustomValues`.
- ~~**A7:** Bölüm 8 → Seed'deki "adım eklemek migration ister" cümlesi değişir: şirketin düzenlediği akış eşitlenmez; şablona
  adım eklemek yalnızca düzenlenmemiş kopyalara gider.~~ Faz 8 · B8'de kalktı.
- **A9:** Bölüm 8 → Yapay zekâ servisinde model ve kullanım.

## 11. Açık konular

1. ~~**Adım numarası**~~ Kapandı (A7): aktif adımlar yeniden numaralanır, pasifler `P{Id}` olur (Bölüm 7). Eski not: Yeniden numaralama (Bölüm 7) geçmişteki "Adım 12" yazılarını değiştirir. Alternatif: kod hiç değişmez,
   yeni adım en büyük + 1 alır. A7'de karar verilir.
2. ~~**Ön koşul listesi:** Bölüm 4'teki yedi tür bugün şirketin süreç dokümanında geçen işlerdir; yeni tür istenirse A4'te eklenir.~~ Faz 8 · B8'de ön koşullar kalktı.
3. **Özel alanlar talep listesinde görünsün mü?** Bu fazda hayır (plan Bölüm 7).
