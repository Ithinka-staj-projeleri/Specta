# Canlıya alma

Yayınlanan Specta tek uygulamadır: API, derlenmiş ekranları da (`wwwroot`) aynı adresten sunar. `ASPNETCORE_ENVIRONMENT`
`Production`'dır (verilmezse zaten budur). Lokal geliştirme değişmez.

## 1. Geliştirme ile canlının farkı

| Konu | Geliştirme | Canlı |
| --- | --- | --- |
| Ekranlar | `ng serve` (4200) | API, `wwwroot`'tan. `/api` ve `/hubs` dışındaki her adres Angular'ındır (`WebAppExtensions`) |
| Migration | Açılışta | Açılışta (`Database:MigrateOnStartup`, `appsettings.Production.json`); öncesinde veritabanı yedeği alınır |
| Örnek kullanıcılar ve projeler | Yüklenir | **Yüklenmez** |
| Platform Yöneticisi | `platform@isdlc.local` | `Platform:AdminEmail` ve `Platform:AdminPassword`; parola ilk girişte değiştirilir |
| Swagger | Açık | Kapalı |
| Dosyalar ve şifreleme anahtarları | `App_Data` | Uygulama klasörünün dışında kalıcı klasör; verilmezse API açılmaz |

Migration'lar boş bir "Ithinka" şirketi de açar (Faz 6'dan kalan kayıt). Kullanıcısı yoktur; Platform Yöneticisi pasife alabilir.

## 2. Ayarlar

Hepsi ortam değişkeni olarak verilir (`:` yerine `__`). Gizli olanlar repoya yazılmaz.

| Ayar | Gizli | Değer |
| --- | --- | --- |
| `ConnectionStrings__Default` | Evet | Veritabanı bağlantısı (Bölüm 3) |
| `Jwt__SigningKey` | Evet | En az 32 karakter rastgele metin; lokaldekinden farklı |
| `Platform__AdminEmail`, `Platform__AdminPassword` | Evet | İlk yönetici; yalnızca hiç Platform Yöneticisi yokken okunur, ilk girişten sonra silinebilir |
| `Storage__RootPath` | | Yüklenen dosyalar; Azure App Service'te `/home/data/files` |
| `DataProtection__KeysPath` | | Şifreleme anahtarları; Azure App Service'te `/home/data/keys` |
| `App__PublicUrl` | | Uygulamanın adresi (`https://…`); e-postadaki bağlantılar bundan kurulur |
| `Email__UserName`, `Email__Password` | Evet | bkz. [email-invitations.md](email-invitations.md) |
| `Agents__ServiceUrl`, `Agents__ServiceKey` | Anahtar | Boşsa yapay zekâ kapalıdır |
| `AzureDevOps__Enabled` | | Ücretsiz Azure SQL'de `false` (Bölüm 3) |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | | `true`: HTTPS'i Azure karşılar, API isteğin HTTPS olduğunu bundan anlar |

## 3. Ücretsiz Azure SQL

Veritabanı kullanılmayınca duraklar ve aylık ücretsiz süre yalnızca uyanıkken harcanır.

- Duraklamış veritabanının uyanması zaman alır; ilk bağlantı beklesin diye bağlantı metnine
  `Connect Timeout=90;ConnectRetryCount=8;ConnectRetryInterval=10` eklenir.
- Azure DevOps eşitlemesi her dakika veritabanına sorar ve onu hep uyanık tutar; bu yüzden kapatılır. Yapay zekâ servisi
  bağlıyken otomasyonlar da 20 saniyede bir sorar (`Automations__IntervalSeconds`, kapatmak için `Automations__Enabled=false`).
- Uygulama sürekli açık tutulsa bile bu ikisi kapalıyken veritabanı duraklayabilir.
