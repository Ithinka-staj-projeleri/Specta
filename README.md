# Specta

Projeleri ve projedeki işi (aşamalar ve görevler) yöneten iş analizi platformu. Birden fazla şirket, her biri kendi
kullanıcıları ve kayıtlarıyla aynı uygulamayı kullanabilir (Faz 6; kurallar [docs/multi-tenancy.md](docs/multi-tenancy.md)).
Projedeki iş Faz 8'den beri sabit bir akışla değil, Linear'daki gibi aşama ve görevlerle izlenir
([docs/work-items.md](docs/work-items.md)).
Kodda kök ad `Isdlc` olarak kalır (çözüm, projeler, veritabanı).
Proje kuralları için [AGENTS.md](AGENTS.md), plan ve iş dağılımı için [PLANNING.md](PLANNING.md).

## Gerekenler

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- [Node.js](https://nodejs.org/) (frontend için)
- [Python 3.11+](https://www.python.org/) (isteğe bağlı: yapay zekâ servisi için)

## Lokalde çalıştırma

### 1. Veritabanı (MSSQL, Docker)

İlk seferde ortam dosyasını oluştur:

```bash
cp .env.example .env
```

Veritabanını başlat (Docker Desktop açık olmalı):

```bash
docker compose up -d
```

Durumunu kontrol et, `STATUS` sütununda `healthy` görünmeli:

```bash
docker compose ps
```

Durdurmak için `docker compose down`. Veriler `isdlc-mssql-data` volume'ünde kalır;
veritabanını tamamen sıfırlamak için `docker compose down -v`.

> 1433 portu bilgisayarında doluysa `.env` içindeki `MSSQL_PORT` değerini değiştir.

### 2. Backend

İlk seferde repo kökünde proje araçlarını (`dotnet-ef`) kur:

```bash
dotnet tool restore
```
İlk seferde JWT anahtarını ve test parolasını kendi bilgisayarına tanıt. Bu değerler repoya yazılmaz.
Anahtar yoksa API açılmaz:

```bash
dotnet user-secrets set "Jwt:SigningKey" "<en az 32 karakterlik rastgele bir metin>" --project backend/src/Isdlc.Api
dotnet user-secrets set "Identity:TestPassword" "<ekipçe belirlenen test parolası>" --project backend/src/Isdlc.Api
```

Rastgele anahtarı PowerShell ile üretebilirsin:

```powershell
([guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N"))
```

Test parolası bütün seed kullanıcılarının (örneğin `elif.yilmaz@isdlc.local`) parolası olur. Parola, API ilk
açıldığında kullanıcının parolası boşsa yazılır. Parolayı sonradan değiştirirsen veritabanını sıfırla
(`docker compose down -v`, sonra `docker compose up -d`). API açıkken Swagger'da önce `POST /api/v1/auth/login`
ile token al, sonra sağ üstteki "Authorize" düğmesine yapıştır. Girişsiz hiçbir uç nokta çalışmaz.

API'yi çalıştır (veritabanı açık olmalı):

```bash
dotnet run --project backend/src/Isdlc.Api
```

Swagger sayfası: http://localhost:5091/swagger

Testleri çalıştır (Docker açık olmalı; testler kendi SQL Server konteynerini açıp kapatır):

```bash
dotnet test backend/Isdlc.sln
```

Geliştirme ortamında API açılırken migration'lar uygulanır ve Ithinka'nın seed verisi (kullanıcılar, örnek
projeler) yüklenir. Örnek projeler aşama, görev ve etiketleriyle gelir; veritabanında hiç proje yokken yüklenir. Veritabanını sıfırdan kurmak için `docker compose down -v` ve `docker compose up -d`,
ardından API'yi yeniden başlat.

### 3. Frontend

```bash
cd frontend
npm install
npm start
```

Uygulama: http://localhost:4200. API'ye giden istekler geliştirme sunucusu üzerinden 5091'e yönlendirilir.

### E-posta (davet ve "Parolamı unuttum")

İsteğe bağlıdır. Kurulmazsa yeni kullanıcı geçici parolayla açılır. Gmail ile kurmak için hesapta 2 Adımlı Doğrulama'yı aç,
[uygulama şifresi](https://myaccount.google.com/apppasswords) üret ve boşluksuz yaz; sonra API'yi yeniden başlat:

```bash
dotnet user-secrets set "Email:UserName" "<gmail adresi>" --project backend/src/Isdlc.Api
dotnet user-secrets set "Email:Password" "<16 harfli uygulama şifresi>" --project backend/src/Isdlc.Api
```

E-postalar gerçekten gider; bağlantılar `App:PublicUrl` adresini (geliştirmede `http://localhost:4200`) açar. Kurallar:
[docs/email-invitations.md](docs/email-invitations.md).

### Görev ekleri (dosyalar)

Görevlere eklenen PDF, Excel ve Word dosyaları veritabanında değil, diskte saklanır. Klasör `Storage:RootPath` ayarıdır;
boşsa API'nin çalıştığı yerde `App_Data/files` kullanılır (git dışında). Başka bir klasör vermek için:

```bash
dotnet user-secrets set "Storage:RootPath" "D:/specta-dosyalar" --project backend/src/Isdlc.Api
```

Dosyalar şirket ve görev klasörlerinde, uygulamanın ürettiği adlarla durur; kullanıcının verdiği ad yalnızca veritabanında
tutulur. Klasör dışarıya açılmaz, dosya yalnızca giriş yapmış ve aynı şirketteki kullanıcıya API üzerinden verilir.
Veritabanını sıfırlarken bu klasörü de boşaltmak gerekir; yoksa eski dosyalar diskte kalır. Kurallar:
[docs/work-items.md](docs/work-items.md) → Dosya depolama.

### Yapay zekâ servisi (isteğe bağlı)

Tutanak formundaki "Yapay zekâ ile karar ve aksiyonları çıkar" butonu bu servisle çalışır. Servis kapalıyken buton
görünmez; uygulamanın geri kalanı etkilenmez. `ai/.env.example` dosyasını `ai/.env` adıyla kopyalayıp
`GEMINI_API_KEY` değerini gir, sonra servisi Docker ile başlat:

```bash
docker compose --profile ai up -d --build
```

Bu komut Bilgi Bankası'nın arama dizinini (Qdrant, `isdlc-qdrant`, port 6333) de açar. Belge işleyen model ilk belgede
indirilir (~1,2 GB). Python ile lokalde çalıştırma ve ayrıntılar: [ai/README.md](ai/README.md). Yalnızca sahte veriyle kullan.

## Canlıya alma

Ayarlar ve geliştirme ortamından farkları: [docs/deployment.md](docs/deployment.md).

## Yeni şirket açma

Uygulamayı kullanan her şirketin kendi kullanıcıları, etiketleri, proje şablonları ve kayıtları vardır; bir
şirket başkasının hiçbir kaydını göremez. Geliştirme ortamında hazır gelen şirket **Ithinka**'dır (seed kullanıcıları ve örnek
projeler onundur).

**1. Platform Yöneticisi girer.** Şirketleri yalnızca Platform Yöneticisi açar; başka bir işi yoktur, şirketlerin kayıtlarını
göremez.
- Geliştirme ortamında API açılırken `platform@isdlc.local` adıyla, test parolasıyla oluşturulur.
- Başka ortamda yapılandırmayla verilir: `Platform:AdminEmail` ve `Platform:AdminPassword`. Bu parola ilk girişte değiştirilir.

**2. Şirketi açar.** Menü → **Şirketler** → **+ Yeni şirket** (`/platform/tenants`):
- Şirket adı ve kodu (küçük harf, rakam ve tire; sonradan değişmez).
- Şirketin ilk yöneticisi: ad soyad, e-posta ve geçici parola (form üretir; "Yeni üret" ile değişir). Yönetici bütün
  yetkilere sahiptir; ilk girişte talep açabilir.
- **Şirketi aç** denince şirket ve ilk yöneticisi oluşur. Şirket boş başlar: Faz 8'den beri hiçbir şablon kopyalanmaz.
  Geçici parola ekranda bir kez gösterilir; kişiye uygulama dışından iletilir.

**3. Şirket Yöneticisi ilk kez girer.** Geçici parolayla girince parola değiştirme ekranı açılır; yeni parola en az 12
karakterdir. Sonra menüde **Yönetim** bölümünü görür:
- **Kullanıcılar** (`/admin/users`): kullanıcı ekler (geçici parolayla), yetki ve şirket yöneticisi işareti verir, pasife
  alır, yeniden geçici parola verir. Kullanıcı silinmez. Yetkiler aşağıda.
- **Talep Alanları** (`/admin/request-fields`): şirketin talep formuna kendi alanlarını ekler (metin, sayı, tarih, seçim,
  evet / hayır; zorunlu ya da değil). Alan silinmez, pasife alınır; pasif alan formda görünmez, projedeki değeri saklı kalır.
- **Etiketler** (`/admin/labels`): görevlere verilen etiketler (ad, renk). Etiket silinmez, pasife alınır.
- **Proje Şablonları** (`/admin/project-templates`): yeni proje açılırken seçilebilen aşama ve görev listeleri. Bir projenin
  Görevler sekmesindeki "Şablon olarak kaydet" ile de oluşturulur.
- **Şirket Ayarları** (`/admin/settings`): yapay zekâ yardımcıları ve metinlerin dış modele gönderilme izni. Yeni şirkette
  ikisi de kapalıdır; ne anlama geldikleri ekranda yazar.

**4. Kullanıcılar çalışmaya başlar.** Proje numaraları ve kayıt kodları her şirkette 1'den başlar.

### Yetkiler

Üç işi yalnızca yetkisi olanlar yapar (Faz 8 · B9; Faz 7'nin altı yetkisinden Satış, Geliştirme ve Test kalktı, bunlar artık
etiket). Liste sabittir ve her şirkette aynıdır; bir kişiye istenen sayıda yetki verilebilir ya da hiç verilmez:

| Yetki | Ne için |
| --- | --- |
| Talep Açma | Talep açmak (şablondan da) |
| Proje Yönetimi | Aşama eklemek, düzenlemek, sıralamak, pasife almak; görevler arasında bekleme bağlantısı kurmak; projeyi Tamamlandı'ya almak ve geri açmak; projenin proje yöneticisi olmak |
| Onay | Talebi reddetmek, ertelemek, değerlendirmeye geri almak; "Onay gerekir" işaretli görevi Tamamlandı'ya almak ve işareti değiştirmek |

- **Gerisi herkese açık.** Görev eklemek, düzenlemek, sorumlu ve etiket vermek, durumu değiştirmek, belge eklemek; risk,
  açık konu, tutanak, gereksinim, formlar, panel, arama ve yapay zekâ yardımcıları için yetki gerekmez.
- **Rol yok:** Kullanıcıya unvan ya da hazır set verilmez; Şirket Yöneticisi gereken yetkileri kutularından tek tek
  işaretler. Yetkisi olmayan kişi de görevlerde ve diğer kayıtlarda çalışır.
- **Yetki eksikse** ekran hangi yetkinin gerektiğini ve kimden isteneceğini yazar: "Bu görevi tamamlamak için «Onay» yetkisi
  gerekir. Şirket yöneticinizden isteyin: Mert Kaya." API de aynı metinle 403 döner.
- **Değişiklik hemen geçerli olur.** Yetkiler token'a yazılmaz; yönetici değiştirince kişinin bir sonraki isteği yeni
  yetkiyle çalışır, yeniden giriş gerekmez.
- **Şirket Yöneticisi** bir işarettir: kullanıcıları, talep alanlarını, etiketleri, proje şablonlarını ve şirket ayarlarını
  yönetir ve **bütün yetkilere sahiptir**; kutuları kilitli görünür. İşaret kaldırılırsa kutulardaki seçim geçerli olur.
  Platform Yöneticisinin şirketi ve yetkisi yoktur.

Kurallar ve uç noktalar: [docs/configurability.md](docs/configurability.md) → Yetkiler.

Ithinka'nın Şirket Yöneticisi seed'den gelir: `mert.kaya@isdlc.local` (`Seed/users.json` → `isTenantAdmin`). Eski bir
veritabanında şirketin hiç aktif yöneticisi yoksa API açılırken bu kullanıcı yönetici yapılır.

Şirketi pasife almak için Platform Yöneticisi şirketler listesinde **Düzenle**'yi kullanır; o şirketin kullanıcıları giriş
yapamaz, açık oturumları en geç bir dakika içinde kapanır.

API ile aynı işler: `POST /api/v1/tenants`, `POST /api/v1/users`, `PUT /api/v1/tenants/current/settings`
([docs/multi-tenancy.md](docs/multi-tenancy.md) → Uç noktalar).
