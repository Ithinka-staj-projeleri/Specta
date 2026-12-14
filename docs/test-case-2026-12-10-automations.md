# Test senaryosu: Mavikıyı'da Otomasyonlar (10 Aralık 2026)

**Mavikıyı Lojistik A.Ş.**'de yeni **Otomasyonlar** menüsü ve iki otomasyon denenir:
- **Talep ön değerlendirmesi**
- **Tutanaktan karar ve aksiyon önerisi**

Bayi Portalı ve Teslimat Takip Uygulaması projelerine dokunulmaz. Bütün kayıtlar bu senaryoda yeni açılır.

Bir adımın **Beklenen** sütunu tutmazsa adım numarasını ve ekran görüntüsünü not et.

**Bekleme süresi:** Asistan kayıt kaydedilir kaydedilmez çalışmaz. Arka plan her 20 saniyede bir bakar. Kayıttan sonra kart
önce "Asistan … inceliyor/okuyor…" der, en geç bir dakika içinde sonuç gelir. Kart kendini yeniler, sayfayı yenilemen gerekmez.

## Kişiler

| Kişi | Senaryodaki rolü |
| --- | --- |
| **Deniz Aksoy** | Şirket Yöneticisi: otomasyonları açar |
| **Semih Beyaz** | Talepleri açar |
| **Burak Tan** | Talebe atanır, tutanağı yazar |
| **Ayla Demir** | Yetkisiz kullanıcı: menüyü görür, değiştiremez |

## 0. Hazırlık

| # | Yap | Beklenen |
| --- | --- | --- |
| 0.1 | API'yi Visual Studio'da yeniden başlat (migration `AddAutomations` açılışta uygulanır). `docker compose up -d --build ai`. Frontend'de `npm start` | Açılışta hata yok |
| 0.2 | **Deniz** → Yönetim → **Şirket Ayarları** | "Yapay zekâ yardımcıları açık" ve "Metinlerin dış modele gönderilmesine izin ver" ikisi de işaretli (değilse işaretle, kaydet) |

## 1. Menü (Deniz, Ayla)

| # | Kim | Yap | Beklenen |
| --- | --- | --- | --- |
| 1.1 | Deniz | Sol menü → Proje Kayıtları → **Otomasyonlar** | İki kart: "Talep ön değerlendirmesi", "Tutanaktan karar ve aksiyon önerisi". Her birinde "Ne zaman", "Yapar", "Asla yapmaz" var. **İkisi de Kapalı**. Çalıştırmalar: "Henüz çalıştırma yok" |
| 1.2 | Ayla | Aynı sayfa | Kartları görür, düğmeler soluk ve tıklanmaz; altta "yalnızca Şirket Yöneticisi açıp kapatabilir" yazar |
| 1.3 | Deniz | İki otomasyonu da **Açık** yap, sayfayı yenile | Açık kalır; kartın sol kenarı renkli olur |

## 2. Talep ön değerlendirmesi (Semih, Burak)

İki talep açılır: ilki normal, ikincisi ilkinin aynısı ve türü "Emin değilim".

| # | Kim | Yap | Beklenen |
| --- | --- | --- | --- |
| 2.1 | Semih | Yeni talep (A): başlık **"Araç bakım takibi"**, tür **Özellik**, atanan **Burak**, açıklama aşağıda → kaydet | Talep Değerlendirmede açılır. Genel sekmesinde "Ön değerlendirme" kartı "Asistan talebi inceliyor…" der |
| 2.2 | Semih | Bekle | Açıklama yeterliyse **kart kaybolur** (söylenecek bir şey yok). Asistan bir bilgi sorduysa "Bir bilgi eksik" ve tek soru görünür. İkisi de doğru |
| 2.3 | Semih | Yeni talep (B): başlık **"Kamyonların servis zamanlarını izleme"**, tür **Emin değilim**, atanan Burak, açıklama aşağıda → kaydet | Kart önce "inceliyor…", sonra **"Başka bir taleple aynı olabilir"**: A talebinin bağlantısı ve neden aynı olduğu. Büyük olasılıkla "Önerilen tür: Özellik" de çıkar |
| 2.4 | Semih | Kartteki A bağlantısına tıkla | A talebi açılır |
| 2.5 | Semih, Burak | Zil | İkisine de B için asistan bildirimi gelir ("…talebiyle aynı işi istiyor olabilir"). Semih talebi kendisi açtığı halde bildirim alır |
| 2.6 | Burak | B'de **"Türü Özellik yap"** | Kart kapanır, talebin türü Özellik olur. Kayıt geçmişinde tür değişikliği **Burak**'ın adıyla görünür, asistanın adıyla değil |
| 2.7 | — | B'yi ve A'yı reddetmeye ya da birleştirmeye bak | Asistan hiçbirini kapatmamış ya da değiştirmemiş; ikisi de Değerlendirmede |

Açıklama A (2.1):

```
Filomuzdaki 40 kamyonun periyodik bakımları Excel'de tutuluyor ve sık sık gecikiyor.
Bakım tarihi yaklaşan aracı filo sorumlusuna e-postayla bildiren, bakım geçmişini araç bazında gösteren bir ekran istiyoruz.
Kullanacak kişi: filo sorumlusu Hakan Yurt. Ocak sonuna kadar gerekli.
```

Açıklama B (2.3):

```
Kamyonların servise ne zaman gireceğini kimse takip etmiyor, Excel dağınık.
Servis zamanı gelen kamyon için uyarı veren bir sistem lazım.
```

## 3. Tutanaktan öneri (Burak)

| # | Kim | Yap | Beklenen |
| --- | --- | --- | --- |
| 3.1 | Burak | A talebi → Toplantı Tutanakları → yeni tutanak (tür Müşteri). Katılımcılar: **Hakan Yurt** (Filo sorumlusu), **Ayla Demir**. Gündem ve özet aşağıda. **"Asistana sor"a basma, karar/aksiyon ekleme**, doğrudan kaydet | Tutanak kaydedilir; kararı ve aksiyonu yok |
| 3.2 | Burak | Tutanağı aç, bekle | "Asistanın önerileri" kartı önce "Asistan tutanağı okuyor…", sonra öneriler: en az bir **karar** (bakım uyarısı e-postayla gidecek) ve **aksiyonlar** (Hakan: araç listesi, Ayla: ekran taslağı, cuma). Her önerinin altında tutanaktaki dayanağı tırnak içinde |
| 3.3 | Burak | Zil | "…tutanağı için asistanın N önerisi var" bildirimi (tutanağı Burak yazdığı için ona) |
| 3.4 | Burak | Ayla'nın aksiyonunda **Ekle** | "Eklendi · AK-…" olur. Tutanağın Aksiyonlar listesinde görünür, sorumlusu **Ayla**. Ayla'ya bildirim gider |
| 3.5 | Burak | Karar önerisinde **Ekle** | Kararlar listesine girer; Açık Konular'da **Kapalı**, sorumlusu **Burak**, termini toplantı tarihi |
| 3.6 | Burak | Hakan'ın aksiyonunda **Çıkar** | "Çıkarıldı" olur, kayıt oluşmaz |
| 3.7 | Burak | Kalan öneri varsa **Kalanları kapat** | Kart kaybolur, tekrar açınca da gelmez |
| 3.8 | Burak | Aynı projede ikinci bir tutanak aç, bu sefer formda **bir aksiyon ekleyerek** kaydet | Bu tutanakta öneri kartı **çıkmaz** (açık konusu olan tutanakta çalışmaz) |

Gündem (3.1):

```
- Araç bakım takibi kapsamı
```

Toplantı özeti (3.1):

```
Hakan Yurt 40 aracın plaka ve son bakım tarihlerini içeren listeyi pazartesiye kadar gönderecek.
Bakım tarihi yaklaşan araç için filo sorumlusuna e-posta gönderilmesine karar verildi; SMS şimdilik yok.
Ayla cuma günü ekran taslağını gösterecek.
```

## 4. Çalıştırmalar ve kullanım (Deniz)

| # | Yap | Beklenen |
| --- | --- | --- |
| 4.1 | Otomasyonlar → Çalıştırmalar | 3 satır (A, B, tutanak), en yeni üstte. Hepsi Tamamlandı. Sonuç sütununda: A "Karara hazır" ya da "Bir bilgi eksik: …"; B "… numaralı taleple aynı olabilir · Uygulandı"; tutanak "N öneri, 2 tanesi eklendi · Kapatıldı" |
| 4.2 | Filtreden **Tutanaktan öneri** seç | Yalnızca tutanak satırı |
| 4.3 | Kayıt sütunundaki bağlantılara tıkla | Talep ve tutanak açılır |
| 4.4 | Kartlardaki sayılar | Talep ön değerlendirmesi: "Bu ay 2 çalıştırma · … token". Tutanaktan öneri: 1 çalıştırma |
| 4.5 | Yönetim → Şirket Ayarları → yapay zekâ kullanımı | "Talep ön değerlendirmesi" ve "Tutanaktan öneri (otomasyon)" satırları var |

## 5. Kapatma ve hata (isteğe bağlı)

| # | Kim | Yap | Beklenen |
| --- | --- | --- | --- |
| 5.1 | Deniz | Talep ön değerlendirmesini **Kapalı** yap. Semih yeni bir talep açsın | Kart hiç çıkmaz; Çalıştırmalar'a satır eklenmez |
| 5.2 | Deniz | Tekrar aç. `docker compose stop ai` ile servisi durdur. Semih yeni bir talep açsın | Yaklaşık bir dakika "inceliyor…" der, sonra kartta hata ve **Tekrar dene** çıkar. Çalıştırmalar'da "Başarısız" |
| 5.3 | Semih | `docker compose start ai`, sonra **Tekrar dene** | Kart yeniden "inceliyor…", sonra sonuç gelir |
| 5.4 | Deniz | Şirket Ayarları'nda "Metinlerin dış modele gönderilmesine izin ver"i kapat → Otomasyonlar | Üstte "Yapay zekâ yardımcıları şirketiniz için kapalı…" uyarısı. Sonra ayarı geri aç |

## Sonuç

| Bölüm | Geçti / Kaldı | Not |
| --- | --- | --- |
| 0 Hazırlık | | |
| 1 Menü | | |
| 2 Talep ön değerlendirmesi | | |
| 3 Tutanaktan öneri | | |
| 4 Çalıştırmalar ve kullanım | | |
| 5 Kapatma ve hata | | |
