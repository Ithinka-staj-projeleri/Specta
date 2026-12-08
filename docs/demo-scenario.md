# Uçtan Uca Demo Senaryosu

Platformun baştan sona gösterimi: bir talebin e-postadan ve bir proje şablonundan açılması, projede görevlerle çalışılması
ve aynı uygulamayı kullanan ikinci bir şirketin açılıp kendi düzenini kurması. Süre: yaklaşık **45 dakika**. Sorumlu: Erva.
Durum: Faz 4–7'de yazıldı ve denendi; **Faz 8 ile baştan yazıldı** (B11: akış yerine görevler, proje şablonları, proje durumu,
üç yetki). Faz 8 hâli henüz ekranda baştan sona denenmedi; ekran metinleri koddan alındı (en alttaki "Denendi").

Anlatılacak hikâye: *"Bir talep sisteme girdiği andan itibaren yapılacak iş görevlerle görünür: kim neyi yapıyor, ne neyi
bekliyor, neyin onayı gerekiyor. Şirket bunu kendi şablonlarıyla kuruyor. Seviye, uygunluk, riskler, toplantılar ve açık
konular projenin içinde. Yapay zekâ öneri hazırlıyor, kaydı kişi yapıyor. Aynı uygulamayı başka bir şirket de kendi
kullanıcıları, etiketleri, soruları ve şablonlarıyla kullanabiliyor; iki şirket birbirinin hiçbir kaydını görmüyor."*

## Hazırlık (demodan önce)

| # | Ne | Nasıl |
| --- | --- | --- |
| 1 | **Temiz veritabanı** | `docker compose down -v` ve `docker compose up -d`, sonra API'yi başlat. Ithinka'nın soru setleri, 7 kullanıcısı, Platform Yöneticisi ve örnek projeler (aşama, görev ve etiketleriyle) baştan yüklenir. Whisper modelini yeniden indirmemek için yalnızca veritabanı volume'ünü silmek yeterli: `docker compose rm -sf mssql`, `docker volume rm isdlc_isdlc-mssql-data`, `docker compose up -d mssql`. Görev eklerinin klasörünü de boşalt (`Storage:RootPath`, varsayılan `App_Data/files`) |
| 2 | Gizli ayarlar | `Jwt:SigningKey` ve `Identity:TestPassword` tanımlı olmalı (README → Backend) |
| 3 | Yapay zekâ servisi | `ai/.env` içinde `GEMINI_API_KEY`, sonra `docker compose --profile ai up -d --build`. Yeni talep formunda "E-postadan doldur (yapay zekâ)" görünüyor mu kontrol et |
| 4 | Uygulama | API (`dotnet run --project backend/src/Isdlc.Api`) ve frontend (`frontend` klasöründe `npm start`): http://localhost:4200 |
| 5 | **Üç tarayıcı penceresi** | 1: normal pencere, **Elif Yılmaz** (Analiz). 2: gizli pencere, sırayla **Mert Kaya** (Şirket Yöneticisi, bütün yetkiler) ve **Ayşe Demir** (Proje Yönetimi). 3: başka bir tarayıcı (ya da ikinci profil), **Platform Yöneticisi** (`platform@isdlc.local`). Aynı tarayıcının iki gizli penceresi oturumu paylaşır; üçüncü kişi için ayrı tarayıcı gerekir |
| 6 | Metinler ve dosya | Aşağıdaki "Sahte e-posta" ve "Sahte toplantı notu" panoya hazır olsun. Göreve eklemek için içinde gerçek bilgi olmayan küçük bir PDF hazırla (*Kapsam-taslak.pdf*). Ses kaydı denenecekse sahte bir kayıt (kendi sesinle okunmuş not) hazırla |
| 7 | Prova | Senaryoyu bir kez baştan sona dene; sonra 1. adımı tekrarla |

**Yalnızca sahte veri kullanılır.** E-posta ve toplantı notları yapay zekâ servisine gönderilir; gerçek müşteri bilgisi girme.
Parolalar belgeye yazılmaz: Ithinka kullanıcılarının parolası ekipçe belirlenen test parolasıdır, yeni şirketin yöneticisinin
geçici parolası demo sırasında ekranda üretilir.

### Demodaki kişiler

| Kişi | Şirket · yetki | Ne yapar |
| --- | --- | --- |
| Elif Yılmaz (`elif.yilmaz@isdlc.local`) | Ithinka · Analiz | Talebi e-postadan ve şablondan açar; uygunluk, seviye, görevler, tutanak, açık konu, risk |
| Mert Kaya (`mert.kaya@isdlc.local`) | Ithinka · Şirket Yöneticisi (bütün yetkiler) | Projeyi şablon olarak kaydeder; "Onay gerekir" işaretli görevi tamamlar ("onayınızı bekliyor" bildirimiyle gelir) |
| Ayşe Demir (`ayse.demir@isdlc.local`) | Ithinka · Proje Yönetimi | Aşama ekler, görevleri birbirine bağlar |
| Can Öztürk | Ithinka · yetkisi yok (ekip üyesi) | Görevlerin ve toplantı aksiyonunun sorumlusu; profili ve iş yükü gösterilir |
| Platform Yöneticisi (`platform@isdlc.local`) | Şirketi yok | Yeni şirketi açar; şirketlerin kayıtlarını göremez |
| Deniz Aydın (`deniz.aydin@ornek-lojistik.example`) | Örnek Lojistik A.Ş. · Şirket Yöneticisi (bütün yetkiler) | Demo sırasında açılır; kullanıcı, etiket, talep alanı, soru ve proje şablonu ekler, talebi açar |
| Ece Kurt (`ece.kurt@ornek-lojistik.example`) | Örnek Lojistik A.Ş. · Onay | Demoda Deniz ekler; giriş yapmaz |

## Akış

Her bölümde: **Ekran** → **Yapılacak** → **Görülmesi gereken** → *Anlatım notu*.

### 1. Giriş, gösterge paneli ve bir proje (3 dk)

Pencere 1 → Elif.

| # | Ekran | Yapılacak | Görülmesi gereken |
| --- | --- | --- | --- |
| 1.1 | Giriş | Elif olarak giriş yap | Üst barda "Specta · Ithinka" ve "Elif Yılmaz" |
| 1.2 | Gösterge Paneli | Göster | "Merhaba, Elif"; **Bana atanan görevler**, **Bana atanan açık konular**, **Ekip iş yükü** (kişi başına açık konu ve açık görev), **Durumlara göre kayıtlar**, **Yüksek riskler**, **Uygunluk kararı bekleyen talepler**, **Son hareketler** |
| 1.3 | Menü → Projeler | Sekmeleri göster | Talepler ve projeler tek listede: **Talepler** (Değerlendirmede), **Aktif** (Planlandı, Devam Ediyor), **Tümü**. Her satırda görev ilerlemesi |
| 1.4 | Proje **14 · Saha Servis Mobil Uygulaması** → **Görevler** | Listeyi "Aşamaya göre" grupla; sonra **Pano** | Beş aşama (Analiz, Tasarım, Geliştirme, Test ve Kabul, Canlıya Geçiş); görevlerde etiketler, sorumlu baş harfleri, "Onay" rozeti; beklediği görev bitmemiş görevlerde kırmızı kilit. Panoda her durum bir sütun |

*Anlatım: "Projedeki iş sabit bir akış değil, şirketin kendi aşama ve görevleri. Kim neyi yapıyor, ne neyi bekliyor bir
bakışta görünüyor."*

### 2. Şablon (3 dk)

Pencere 2 → Mert.

| # | Ekran | Yapılacak | Görülmesi gereken |
| --- | --- | --- | --- |
| 2.1 | Proje 14 → Görevler → **Şablon olarak kaydet** | Ad *Mobil uygulama projesi*, kaydet | "Mobil uygulama projesi şablonu kaydedildi." Düğme yalnızca Şirket Yöneticisine görünür |
| 2.2 | Menü → Yönetim → **Proje Şablonları** | Şablonu aç | Listede *Mobil uygulama projesi · 5 aşama · 13 görev* (mükerrer görev alınmaz). Düzenleyicide aşamalar ve görevler; görevlerin öncelik, "Onay gerekir", etiketler ve **Bekler** bağlantıları. Sorumlu, termin ve durum şablonda yok |

*Anlatım: "Şirket iyi giden bir projeyi tek tıkla şablon yapıyor; sonraki projeler aynı iskeletle başlıyor."*

### 3. E-postadan ve şablondan talep (3 dk)

Pencere 1 → Elif.

| # | Ekran | Yapılacak | Görülmesi gereken |
| --- | --- | --- | --- |
| 3.1 | Projeler → "+ Yeni talep" | **E-postadan doldur (yapay zekâ)** bölümünü aç, sahte e-postayı yapıştır, **Yapay zekâ ile doldur** | 10–15 saniye sonra form dolar: talep türü yeni yazılım projesi, proje adı, talep tarihi (e-postadaki tarih), talep sahibi *Demo Lojistik A.Ş.*, talebi ileten *Hakan Yıldız*, iletişim, açıklama, notlar, kanal E-posta. **Talep Kaynağı boş kalabilir**: "Dış Talepler (Müşteri)"yi elle seç. Model her seferinde birebir aynı cevabı vermeyebilir |
| 3.2 | Yeni talep | Proje adını *Saha Ekibi Stok Takibi* yap; **Proje şablonu**: *Mobil uygulama projesi (5 aşama, 13 görev)*. Kaydet | Proje sayfası: **No 20**, durum **Değerlendirmede**. Görevler sekmesinde beş aşama, `GRV-001`–`GRV-013`, hepsi Bekleyen, şablondaki bağlantılar ve kilitler |
| 3.3 | Proje → **Düzenle** | Atananlar: Ayşe Demir'i ekle, kaydet | Başlıkta "Atananlar: …, Ayşe Demir". Ayşe'ye "talebi size atandı" bildirimi gider |

*Anlatım: "Yapay zekâ kayıt açmaz, formu doldurur; kontrol edip kaydeden kişidir. E-posta adresi ve telefon modele gitmeden
gizlenir. Şablon seçilince proje boş değil, işin iskeletiyle başlıyor."*

*Yedek:* Yapay zekâ "servis yoğun" derse formu elle doldur (alanlar 3.1'deki gibi). Uygulamanın geri kalanı etkilenmez.

### 4. Uygunluk, seviye ve karar (4 dk)

| # | Ekran | Yapılacak | Görülmesi gereken |
| --- | --- | --- | --- |
| 4.1 | **Seviye & Uygunluk** → Müşteri uygunluğu | 10 soruya 0–10 puan ver (8, 7, 8, 6, 5, 7, 8, 8, 6, 7) | **70 / 100 · Şartlı uygun**. Sonuç bir öneridir; kararı kişi verir |
| 4.2 | Seviye belirleme | 26 soruda her birinin ortadaki seçeneğini seç | **Doküman seviyesi: Seviye 2**, **Araştırma süresi: 5 gün** |
| 4.3 | **Seviyeyi projeye uygula** | — | Projede Seviye 2 · 5 gün; Genel Bilgiler'de de Seviye 2 |
| 4.4 | Proje başlığındaki **Durum** → Yeni durum: *Planlandı* | Kaydet | Durum **Planlandı**; proje Projeler → Aktif sekmesine geçer |

*Anlatım: "Uygunluk ve seviye şirketin kendi formlarındaki sorulardan, eşikleri de form tanımından hesaplanıyor. Talebin
kabulü bir durum değişikliği: kim yaptı, ne zaman yaptı kayıtta."*

*Not:* Bir cevap kaydedilirken butonlar bir an kilitlenir; çok hızlı tıklanırsa ikinci tıklama alınmaz. Sakin sırayla seç.

### 5. Görevlerle çalışma (8 dk)

Proje → **Görevler**, "Aşamaya göre" gruplu.

| # | Yapılacak | Görülmesi gereken |
| --- | --- | --- |
| 5.1 | `GRV-001` ve `GRV-002`'yi kutucuklarla seç → seçili birine **sağ tık** → Sorumlu → *Elif Yılmaz* | "2 görev güncellendi."; ikisinde de "EY" |
| 5.2 | Aynı ikisi seçiliyken sağ tık → Durum → *Devam Ediyor* | "1 görev güncellendi. Değişmeyen görevler: GRV-002: Bu görev başlamadan önce şu görevler bitmeli: GRV-001 …". Kural her göreve ayrı uygulanır |
| 5.3 | `GRV-002`'ye sağ tık → Sorumlu → *Can Öztürk*; sonra `GRV-001`'e sağ tık → Durum → *Tamamlandı* | `GRV-002`'nin kilidi kalkar. Can'a "GRV-002 … görevi artık başlayabilir." bildirimi gider |
| 5.3a | `GRV-002`'ye sağ tık → Durum → *Tamamlandı* | `GRV-003`'ün kilidi kalkar (şablonda `GRV-003`, `GRV-002`'yi bekliyor) |
| 5.4 | `GRV-003` *Kapsam dokümanı hazırlanır* ("Onay" rozetli) → başlığına tıkla | Sağda görev paneli: durum, öncelik, aşama, termin, sorumlular, etiketler, "Onay gerekir" (Elif değiştiremez: "İşareti yalnızca Onay yetkisi olan değiştirir."), **Beklediği görevler**, **Belgeler**, **Değişiklik geçmişi** |
| 5.5 | Panelde **Belgeler** → *Kapsam-taslak.pdf* ekle; durum *İncelemede*, kaydet (5.3a yapılmadıysa "Bu görev başlamadan önce şu görevler bitmeli: GRV-002 …" uyarısı çıkar) | Belge listede; geçmişte "Belge ekledi: Kapsam-taslak.pdf". Mert'e "GRV-003 Kapsam dokümanı hazırlanır görevi onayınızı bekliyor." bildirimi gider |
| 5.6 | `GRV-003`'ü yeniden aç, durumu *Tamamlandı* yap, kaydet | Uyarı: "Bu görevi tamamlamak için «Onay» yetkisi gerekir. Şirket yöneticinizden isteyin: Mert Kaya." Görev İncelemede kalır |
| 5.7 | **Pano** → bir kartı *Yapılacak* sütunundan *Devam Ediyor* sütununa sürükle | Kart taşınır; bekleme kuralı burada da geçerlidir |
| 5.8 | Proje başlığındaki **Durum** → *Devam Ediyor* | Durum **Devam Ediyor** |

*Anlatım: "Linear'daki gibi: sağ tıkla durum, sorumlu, etiket, termin; birden çok görevde aynı anda. Bir görev beklediği
iş bitmeden başlayamıyor ve sistem nedenini söylüyor. Bazı görevler onay istiyor; onaycıya haber gidiyor, belge görevin
içinde, her değişiklik görevin geçmişinde."*

### 6. Toplantı, yapay zekâ ve açık konular (5 dk)

Proje → **Toplantı Tutanakları** → "+ Tutanak oluştur".

| # | Yapılacak | Görülmesi gereken |
| --- | --- | --- |
| 6.1 | Tür: Analiz Oturumu, tarih: bugün, tutanağı yazan: Elif Yılmaz | — |
| 6.2 | *(İsteğe bağlı)* **Ses kaydından metne çevir** → sahte kayıt | Kayıt metne çevrilip "Ham toplantı notları"na eklenir. Kayıt bilgisayarda işlenir, dışarı gönderilmez. İlk çağrıda model indirilecekse daha uzun sürer. Metni okuyup düzelt, sonra 6.3'teki notu yapıştır |
| 6.3 | Ham notlara sahte toplantı notunu yapıştır → **Yapay zekâ ile karar ve aksiyonları çıkar** | Yarım dakika kadar sürer. Sonra "1 karar ve 1 aksiyon forma eklendi". Aksiyon (mobil ekran taslakları) **Can Öztürk**'e, termin "cuma"nın tarihi. Katılımcılar, gündem, özet ve sonraki adımlar boş alanlara önerilir; formda yeri olmayan bağımlılık, soru ve varsayım ayrı listelenir |
| 6.4 | Katılımcıları ve gündemi kontrol et, **Tutanağı kaydet** | `TT-001` · "1 karar · 1 aksiyon · 1 aksiyon açık". Açık Konular'da `AK-001` (aksiyon, Can Öztürk) ve `AK-002` (karar, kapandı), ikisinde de "Tutanak: TT-001" |
| 6.5 | **Açık Konular** → "+ Kayıt ekle": tür Soru, konu *Saha ekibi çevrimdışı çalışabilmeli mi?*, sorumlu listesini göster | Her kişinin yanında iş yükü: açık konu ve açık görev sayısı. Sorumluyu seçip kaydet |
| 6.6 | `AK-001` → **Düzenle** → **Bağlantıyı kopyala** | "Kopyalandı"; bağlantıyı açan kişi doğrudan bu kayda gelir. Görevlerde de aynı düğme var |

*Anlatım: "Yapay zekâ toplantıdan kimin neyi ne zamana yapacağını çıkarıyor, kişiyi ekipten eşleştiriyor; kaydeden yine kişi.
Sorumlu seçerken herkesin elindeki iş görünüyor."*

### 7. Risk, yetki ve onay (5 dk)

| # | Ekran | Yapılacak | Görülmesi gereken |
| --- | --- | --- | --- |
| 7.1 | Pencere 1 · Riskler | "+ Risk ekle": *ERP stok servislerinin dokümantasyonu eksik*, Teknik, sorumlu Can Öztürk, olasılık 4, etki 4, önleyici aksiyon *Servis sahibiyle teknik çalıştay; POC ile doğrulama*. Kaydet | `RSK-001`, *4 × 4*, **16 · Yüksek**; ısı haritasında 4 × 4 hücresinde 1 |
| 7.2 | Pencere 1 · Görevler | — | Elif'te **Aşamalar** düğmesi ve görev panelinde bağlantı ekleme yok; panelde "Bağlantı eklemek ve kaldırmak için Proje Yönetimi yetkisi gerekir." |
| 7.3 | Pencere 2 → çıkış, **Ayşe Demir** | Zil: *"20 · RSK-001 yüksek risk (skor 16)"* ve atanma bildirimi. Görevler → **Aşamalar** → "+ Yeni aşama" *Bakım*, kaydet; bir görevin panelinde **Önceki göreve bağla** | Aşama listenin sonunda; bağlanan görevde kilit |
| 7.4 | Pencere 2 → çıkış, **Mert Kaya** | Zil: *"GRV-003 Kapsam dokümanı hazırlanır görevi onayınızı bekliyor."* Bildirime tıkla, görevi *Tamamlandı* yap | Görev tamamlanır; onu bekleyen `GRV-004` ve `GRV-005`'in kilidi kalkar (sorumlusu olan bekleyen göreve "artık başlayabilir" bildirimi gider). Bildirim okundu |

*Anlatım: "Üç yetki var: talep açmak Analiz, aşama ve bağlantılar Proje Yönetimi, onay gereken görevler ve talebi reddetmek
Onay. Gerisi herkese açık. Yetkisi olmayan ekranda kimden isteyeceğini görüyor."*

### 8. Projenin hafızası (3 dk)

Pencere 1 → Elif.

| # | Ekran | Yapılacak | Görülmesi gereken |
| --- | --- | --- | --- |
| 8.1 | Proje → **Zaman Çizelgesi** | Göster | En yeni önce: durum değişiklikleri, tutanak, kararlar, "Kayıt açıldı · 20" |
| 8.2 | **Kayıt Geçmişi** | "Görev" süzgecini seç | Görevlerin her değişikliği: eski → yeni değer, kim, ne zaman |
| 8.3 | Üst bardaki arama (Ctrl+K) | *stok* yaz | Projeler grubunda *20 · Saha Ekibi Stok Takibi*; tutanak, açık konu ve risk de aranabilir |
| 8.4 | Bir görevin sorumlusuna tıkla (Can Öztürk) | Profil | Uzmanlık alanları, "benimle nasıl çalışılır" notu, açık görevleri ve açık konuları |
| 8.5 | Menü → Projeler → **14** → **Ek Geliştirmeler** | Göster | *14 / EG-01 · Servis Formuna Müşteri İmzası*: ana projenin numarasıyla, kendi görevleriyle |

*Anlatım: "Projede olan her şey tek yerde ve kayıtlar silinmiyor; görevden kaldırılan sorumlu ya da belge bile geçmişte
görünüyor."*

### 9. İkinci şirket (6 dk)

Pencere 3 → Platform Yöneticisi.

| # | Ekran | Yapılacak | Görülmesi gereken |
| --- | --- | --- | --- |
| 9.1 | Giriş | `platform@isdlc.local` ile gir | Doğrudan **Şirketler** ekranı; menüde yalnızca bu var. Listede Ithinka (7 kullanıcı) |
| 9.2 | "+ Yeni şirket" | Ad *Örnek Lojistik A.Ş.*, kod *ornek-lojistik*; ilk yönetici *Deniz Aydın*, *deniz.aydin@ornek-lojistik.example*. Geçici parola form tarafından üretilir. **Şirketi aç** | "Örnek Lojistik A.Ş. açıldı. İlk yönetici …, geçici parola …. Kişiye iletin; ilk girişte değiştirecek." Listede 1 kullanıcıyla yeni şirket |
| 9.3 | Çıkış → Deniz ile geçici parolayla giriş | — | **Parolanızı değiştirin**; başka bir sayfaya gidilemez. Yeni parola (en az 12 karakter) → panel |
| 9.4 | Gösterge Paneli ve menü | Göster | "Merhaba, Deniz"; her sayı 0. Menüde **Yönetim → Kullanıcılar, Talep Alanları, Etiketler, Soru Setleri, Proje Şablonları, Şirket Ayarları** |
| 9.5 | Arama ve adres çubuğu | *stok* ara; Ithinka projesinin adresini yapıştır | **Sonuç bulunamadı.** ve **Proje bulunamadı.** Ithinka'nın kaydı görünmez |
| 9.6 | Projeler → "+ Yeni talep" | Formu aç, **Vazgeç** | Form açılır: şirket yöneticisi bütün yetkilere sahiptir, ilk girişte talep açabilir |
| 9.7 | Yönetim → Kullanıcılar → Deniz → **Düzenle** | Göster, **Vazgeç** | Listede **Tüm yetkiler**; formda üç kutu işaretli ve kilitli: "Şirket yöneticisi bütün yetkilere sahiptir" |
| 9.8 | "+ Yeni kullanıcı" | *Ece Kurt*, *ece.kurt@ornek-lojistik.example*, **Onay** kutusunu işaretle. Kaydet | Listede Ece Kurt · **Onay** · "Geçici parola" |
| 9.9 | Yönetim → Şirket Ayarları | Yalnızca **Yapay zekâ yardımcıları açık**'ı işaretle, kaydet | "Ayarlar kaydedildi." Ses kaydından metne çevirme açılır; metni dış modele gönderen yardımcılar kapalı kalır |

*Anlatım: "Aynı uygulama, ayrı şirketler. Her şirket kendi kullanıcısını kendisi yönetiyor ve boş başlıyor: hiçbir şablon,
soru ya da etiket başka şirketten gelmiyor."*

### 10. Şirketin kendi düzeni (6 dk)

Pencere 3 → Deniz. Örnek Lojistik'in taleplerinde bölge belli olmalı, depo projeleri hep aynı iskeletle başlamalı.

| # | Ekran | Yapılacak | Görülmesi gereken |
| --- | --- | --- | --- |
| 10.1 | Yönetim → Talep Alanları → "+ Yeni alan" | *Bölge*, tür *Seçim*, seçenekler *Marmara*, *Ege*, *İç Anadolu*, **Zorunlu**. Kaydet | Listede "Bölge · Zorunlu · Seçim · Aktif" |
| 10.2 | Yönetim → Etiketler | *Depo* (yeşil) ve *Yazılım* (mavi) ekle | İki etiket, önizlemedeki renkleriyle |
| 10.3 | Yönetim → Soru Setleri → *Talep Anlama Soru Listesi* | "+ Yeni soru": *Kaç depoda kullanılacak?*, kaydet | Set boştu; ilk soru **1** numarayla eklenir. Ortak seçenekler ve eşikler hazır gelir |
| 10.4 | Yönetim → Proje Şablonları → "+ Yeni şablon" | Ad *Depo projesi*. "+ Aşama" *Keşif* ve *Kurulum*. Keşif'e "+ Görev" *Depo yerinde incelenir* (etiket Depo); Kurulum'a *Barkod okuyucular kurulur* (etiket Yazılım, **Onay gerekir**, **Bekler**: *Depo yerinde incelenir*). Kaydet | Listede *Depo projesi · 2 aşama · 2 görev* |
| 10.5 | Projeler → "+ Yeni talep" | *Depo Stok Takibi*, talep sahibi *Ege Depo Birimi*, ileten *Selin Koç*, açıklama, e-posta, kurum içi, şablon *Depo projesi*. Bölge'yi boş bırakıp kaydet; sonra *Ege* seç, kaydet | Önce Bölge'nin altında "Bu alan zorunludur." Sonra **No 1** (numaralar her şirkette 1'den başlar); Görevler'de iki aşama, `GRV-001`, `GRV-002` kilitli |
| 10.6 | Proje → **Talep Analizi** | Göster | Formda 10.3'te eklenen soru |

*Anlatım: "Şirket kendi formuna alan, kendi görevlerine etiket, kendi analizine soru ve kendi işine şablon ekledi. Kod
değişmedi. Değişiklik yalnızca Örnek Lojistik'te: Ithinka'nın soruları ve şablonları aynı."*

### Kapanış (1 dk)

Pencere 1 → Elif → Gösterge Paneli: **Son hareketler**'de demoda yapılanlar, **Yüksek riskler**'de `RSK-001`, **Bana atanan
görevler**'de `GRV-001`. Örnek Lojistik'in talebi burada görünmez. Sonraki adım: şirket formlarının yapay zekâ ile
doldurulması (DOCX; bkz. [ai-vision.md](ai-vision.md)).

## Sahte e-posta

```
Kimden: Hakan Yıldız <hakan.yildiz@demolojistik.example>
Tarih: 24 Kasım 2026
Konu: Saha ekibi için stok sayım uygulaması

Merhaba,

Saha ekibimiz depolardaki stokları şu an kâğıda yazıp ofise taşıyor. Sayımın telefondan yapılabileceği, farkların
merkeze anında düşeceği bir uygulama istiyoruz. Yaklaşık 40 saha personeli kullanacak; ERP'deki stok servisleriyle
konuşması gerekiyor.

Bu konuyu bir toplantıda konuşabilir miyiz?

Hakan Yıldız
Operasyon Müdürü, Demo Lojistik A.Ş.
0212 555 00 00
```

## Sahte toplantı notu

```
Saha Ekibi Stok Takibi – Analiz toplantısı
Katılımcılar: Elif Yılmaz, Can Öztürk, Hakan Yıldız (Demo Lojistik)

Saha personeli stok sayımını telefondan girecek; tablet desteği ilk fazda olmayacak, karar verildi.
Depo listesini Demo Lojistik BT gelecek hafta salıya kadar gönderecek.
Mobil ekran taslaklarını Can Öztürk cuma gününe kadar hazırlayacak.
Sayım farklarının hangi tutardan sonra onaya düşeceği belli değil, Hakan Bey finansla konuşacak.
Barkod okuyucu olarak telefon kamerasının yeterli olacağı varsayılıyor.
```

## Bilerek gösterilmeyenler

| Konu | Neden |
| --- | --- |
| Süreç iyileştirme (`SI-001`) | Menü → Süreç İyileştirme → "+ Yeni öneri". Zaman varsa gösterilir; öneri de görevlerle yürür |
| Talebi reddetme ve erteleme | Proje başlığındaki Durum → **Reddet** / **Ertele** (Onay) Talep Ret / Erteleme Formu'nu açar. Gösterilirse demodaki yeni talep değil, ayrı bir taleple yapılır |
| Şirketi pasife alma | Platform Yöneticisi → Şirketler → Düzenle. Gösterilirse o şirketin açık oturumları en geç bir dakika içinde kapanır; demodaki Örnek Lojistik'le yap, Ithinka'yla değil |

## Bir şey ters giderse

| Durum | Ne yapılır |
| --- | --- |
| Yapay zekâ bölümü görünmüyor | Servis kapalı ya da az önce açıldı. Sayfayı yenile; olmazsa elle gir |
| Yapay zekâ "servis yoğun" diyor | Model sağlayıcısı geçici olarak cevap vermiyor. Bir kez daha dene; olmazsa elle gir |
| Giriş yapılamıyor | Test parolası tanımlı mı (README); veritabanı sıfırlandıysa API'yi parola tanımlıyken yeniden başlat |
| İkinci şirkette giriş "E-posta veya parola hatalı" diyor | Geçici parola yanlış kopyalandı. 9.2'deki mesaj parolayı bir kez gösterir; mesajı kapatmadan kopyala |
| Seviye / uygunluk cevabı işaretlenmedi | Önceki tıklama kaydedilirken butonlar kilitliydi; bir saniye bekleyip tekrar tıkla |
| Zilde bildirim görünmüyor | Zil dakikada bir yenilenir; sayfayı yenile. Kimse kendi işlemi için bildirim almaz |
| Örnek projelerin görevleri yok | Veritabanı sıfırlanmadan eski verilerle açılmış; örnek projeler yalnızca hiç proje yokken yüklenir (Hazırlık 1) |
| Şablon listesinde 3.2'de şablon çıkmıyor | 2. bölüm atlandı ya da şablon pasif; Mert ile 2.1'i yap |
| Görev "Devam Ediyor"a geçmiyor | Beklediği görev bitmemiş; mesajda adı yazar (5.2). Önce onu tamamla |
| Talep formu açılmıyor, "yetkisi gerekir" yazıyor | Kişinin Analiz yetkisi yok. Kullanıcılar'dan kutusu işaretlenir; yeniden giriş gerekmez, sayfayı yenile. Şirket yöneticisinde bu olmaz |

## Denendi

Faz 4–7 senaryosunun adımları temiz veritabanında, uygulamada denendi; o zamanki ekran metinleri bu denemelerden alındı.

- **25 Kasım 2026:** O zamanki 1, 2.2, 2.3, 3, 4.5, 5, 6, 7. Yapay zekâ adımları denenemedi: Gemini gün boyu 503 döndü.
  Denerken bulunan hata: yalnızca "yapay zekâ açık" olan şirkette ses kaydı düğmesi görünmüyordu; #174 ile düzeltildi.
- **26 Kasım 2026 (prova):** E-posta yardımcısı, uygunluk ve seviye, tutanak ve yapay zekâ önerisi, açık konular, Şirket
  Yöneticisi ekranları. Bulunanlar: e-posta yardımcısı talep kaynağını boş bırakabiliyor (3.1), tutanak önerisi yarım dakika
  kadar sürüyor (6.3), kayıt bağlantısı açık konunun düzenleme penceresinde (6.6). Belge bunlara göre düzeltildi.
- **30 Kasım 2026 (Faz 7):** İkinci şirket, yetkiler ve talep alanları ekranda denendi. Bulunanlar (#197 ile düzeltildi):
  kural etiketi alanın adı yerine anahtarını gösteriyordu; sayfa dili `en` olduğu için büyük harfli başlıklarda "İ" yerine
  "I" çıkıyordu.
- **2 Aralık 2026 (Faz 8, parça parça):** Görevler sekmesi (1.4, 5.1–5.3, 5.7 dışında), aşamalar ve bekleme bağlantısı (7.3),
  etiketler, görev panelindeki değişiklik geçmişi, "Şablon olarak kaydet" ve şablon düzenleyici (2.1–2.2) Mert ve Ayşe ile
  ekranda denendi. Sürükle-bırak (5.7) ve şablondan talep açma (3.2) ekranda denenmedi; şablondan talep açmayı servis
  testleri kontrol ediyor.
- **Faz 8 senaryosu baştan sona henüz denenmedi.** Temiz veritabanında prova yapılınca bu bölüm güncellenecek.
